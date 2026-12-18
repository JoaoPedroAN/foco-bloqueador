using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Foco.Nucleo;
using Foco.Nucleo.Dns;

namespace Foco.Servico.Dns;

public sealed record ResultadoDnsRede(bool Alterou, int Erros);

/// <summary>
/// Aplica e restaura a configuração DNS das placas de rede (127.0.0.1 / ::1 <-> DHCP ou estático original)
/// e as regras de firewall (FocoBloqueador / FocoBloqueadorDev), com manifesto atômico, backup de originais pendentes,
/// coordenação PROD/DEV. A restauração só altera interfaces identificadas no manifesto.
/// </summary>
public sealed class AplicadorDnsRede
{
    private const int VersaoSchema = 1;
    private static readonly JsonSerializerOptions OpcoesJson = new() { WriteIndented = true };

    private readonly string _caminhoManifesto;
    private readonly string _caminhoBackup;
    private readonly string _caminhoCoordenacao;
    private readonly ConfigServico _config;
    private readonly string _caminhoExe;
    private readonly ISistemaDnsRede _sistema;
    private readonly Action<string> _log;

    public AplicadorDnsRede(
        string caminhoManifesto,
        ConfigServico config,
        string caminhoExe,
        ISistemaDnsRede sistema,
        Action<string>? log = null,
        string? caminhoCoordenacao = null)
    {
        PlanejadorRedeDns.ValidarGrupoFirewallPermitido(config.NomeGrupoFirewall);
        if (sistema is SistemaDnsRedeWindows)
            ContextoExecucao.ExigirAutorizacaoSistemaReal("aplicador de DNS/firewall real");

        _caminhoManifesto = Path.GetFullPath(caminhoManifesto);
        var dirMan = Path.GetDirectoryName(_caminhoManifesto) ?? AppContext.BaseDirectory;
        var baseNome = Path.GetFileNameWithoutExtension(_caminhoManifesto);
        _caminhoBackup = Path.Combine(dirMan, baseNome + ".backup.json");

        var usaPastaConfig = string.Equals(
            dirMan.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(config.PastaDados).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);
        var pastaCoord = usaPastaConfig
            ? Path.Combine(Path.GetDirectoryName(dirMan) ?? dirMan, "FocoCompartilhado")
            : dirMan;
        _caminhoCoordenacao = Path.GetFullPath(caminhoCoordenacao ?? Path.Combine(pastaCoord, "dns-coordenacao.json"));

        _config = config;
        _caminhoExe = Path.GetFullPath(caminhoExe);
        _sistema = sistema;
        _log = log ?? (_ => { });
    }

    private string AmbienteAtual => _config.EhDev ? "Dev" : "Producao";

    private void ExigirAutorizacaoSeReal()
    {
        if (_sistema is SistemaDnsRedeWindows)
            ContextoExecucao.ExigirAutorizacaoSistemaReal("operação real de DNS/firewall");
    }

    public bool TemPendenciasDeLimpeza()
    {
        ExigirAutorizacaoSeReal();
        if (File.Exists(_caminhoManifesto) || File.Exists(_caminhoBackup))
            return true;
        if (_sistema.AlgumaRegraFirewallPresente(_config.NomeGrupoFirewall))
            return true;
        if (!File.Exists(_caminhoCoordenacao))
            return false;
        try
        {
            return ComTravaCoordenacao(() => CarregarCoordenacao()?.AmbientesAtivos.Contains(AmbienteAtual) == true);
        }
        catch (TimeoutException)
        {
            return true;
        }
    }

    public ResultadoDnsRede Aplicar()
    {
        ExigirAutorizacaoSeReal();
        var backup = CarregarBackup();
        var manifesto = CarregarManifesto() ?? NovoManifestoVazio();
        var alterou = false;
        var erros = 0;

        // 1. Trocar DNS das placas ativas para 127.0.0.1 / ::1 salvando originais antes
        try
        {
            ComTravaCoordenacao(() =>
            {
                var coord = CarregarCoordenacao() ?? new CoordenacaoDnsData();
                var originaisPorGuid = (manifesto.Interfaces ?? []).ToDictionary(i => i.IdInterface, StringComparer.OrdinalIgnoreCase);
                if (backup?.Interfaces is not null)
                    foreach (var bi in backup.Interfaces) originaisPorGuid.TryAdd(bi.IdInterface, bi);
                if (coord.Interfaces is not null)
                    foreach (var ci in coord.Interfaces) originaisPorGuid.TryAdd(ci.IdInterface, ci);

                var ativas = _sistema.ObterInterfacesAtivas();
                var novasOriginais = false;
                foreach (var iface in ativas)
                {
                    if (!originaisPorGuid.ContainsKey(iface.IdInterface))
                    {
                        originaisPorGuid[iface.IdInterface] = iface;
                        novasOriginais = true;
                    }
                }

                var listaOriginais = originaisPorGuid.Values.OrderBy(i => i.Indice).ToList();
                if (novasOriginais || backup is null || !coord.AmbientesAtivos.Contains(AmbienteAtual))
                {
                    backup = GarantirBackup(backup, listaOriginais);
                    manifesto = manifesto with { Interfaces = listaOriginais };
                    SalvarManifesto(manifesto);
                    coord = coord with
                    {
                        Interfaces = listaOriginais,
                        AmbientesAtivos = [.. coord.AmbientesAtivos, AmbienteAtual]
                    };
                    SalvarCoordenacao(coord);
                }

                var mudouPlaca = false;
                foreach (var iface in ativas)
                {
                    if (!PlanejadorRedeDns.EstaApontandoParaFiltroLocal(iface))
                    {
                        _sistema.AplicarDnsLoopback(iface);
                        mudouPlaca = true;
                        alterou = true;
                        var aplicada = _sistema.ObterInterfacesAtivas().FirstOrDefault(i =>
                            string.Equals(i.IdInterface, iface.IdInterface, StringComparison.OrdinalIgnoreCase));
                        if (aplicada is null || !PlanejadorRedeDns.EstaApontandoParaFiltroLocal(aplicada))
                            throw new InvalidOperationException($"O Windows não confirmou a mudança de DNS da interface {iface.Nome}.");
                    }
                }
                if (mudouPlaca) _sistema.LimparCacheDns();
            });
        }
        catch (Exception e)
        {
            erros++;
            _log($"dns-rede: falha ao redirecionar DNS das placas: {e.Message}");
        }

        if (erros > 0)
        {
            var reversao = Reverter();
            return new(alterou || reversao.Alterou, erros + reversao.Erros);
        }

        // 2. Garantir regras de firewall do grupo deste ambiente
        try
        {
            if (!_sistema.RegrasFirewallAtivas(_config.NomeGrupoFirewall, _caminhoExe))
            {
                if (!manifesto.RegrasFirewallCriadas)
                {
                    manifesto = manifesto with { RegrasFirewallCriadas = true };
                    SalvarManifesto(manifesto);
                }
                _sistema.GarantirRegrasFirewall(_config.NomeGrupoFirewall, _caminhoExe);
                alterou = true;
            }
        }
        catch (Exception e)
        {
            erros++;
            _log($"dns-rede: falha ao aplicar firewall {_config.NomeGrupoFirewall}: {e.Message}");
        }

        return new(alterou, erros);
    }

    public ResultadoDnsRede Reverter()
    {
        ExigirAutorizacaoSeReal();
        if (!TemPendenciasDeLimpeza()) return new(false, 0);

        var backup = CarregarBackup();
        var manifesto = CarregarManifesto();
        var alterou = false;
        var erros = 0;

        // 1. Remover regras de firewall do grupo deste ambiente
        try
        {
            if (manifesto?.RegrasFirewallCriadas == true || _sistema.AlgumaRegraFirewallPresente(_config.NomeGrupoFirewall))
            {
                _sistema.RemoverRegrasFirewall(_config.NomeGrupoFirewall);
                if (_sistema.AlgumaRegraFirewallPresente(_config.NomeGrupoFirewall))
                    throw new InvalidOperationException($"Regras de firewall do grupo {_config.NomeGrupoFirewall} permaneceram após remoção.");
                alterou = true;
            }
            if (manifesto is not null && manifesto.RegrasFirewallCriadas)
            {
                manifesto = manifesto with { RegrasFirewallCriadas = false };
                SalvarManifestoOuApagar(manifesto);
            }
        }
        catch (Exception e)
        {
            erros++;
            _log($"dns-rede: falha ao remover firewall {_config.NomeGrupoFirewall}: {e.Message}");
        }

        // Sem confirmação da remoção, o DNS externo pode continuar inacessível.
        if (erros > 0) return new(alterou, erros);

        // 2. Restaurar DNS original das placas (se nenhum outro ambiente ainda estiver ativo)
        try
        {
            ComTravaCoordenacao(() =>
            {
                var coord = CarregarCoordenacao();
                var restantes = coord is null
                    ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    : new HashSet<string>(coord.AmbientesAtivos.Where(a => !string.Equals(a, AmbienteAtual, StringComparison.OrdinalIgnoreCase)),
                        StringComparer.OrdinalIgnoreCase);

                if (restantes.Count > 0)
                {
                    SalvarCoordenacao(coord! with { AmbientesAtivos = restantes });
                    if (manifesto is not null)
                    {
                        manifesto = manifesto with { Interfaces = [] };
                        SalvarManifestoOuApagar(manifesto);
                    }
                    return;
                }

                var alvos = new Dictionary<string, ConfiguracaoDnsInterface>(StringComparer.OrdinalIgnoreCase);
                foreach (var lista in new[] { coord?.Interfaces, backup?.Interfaces, manifesto?.Interfaces })
                {
                    if (lista is null) continue;
                    foreach (var i in lista) alvos.TryAdd(i.IdInterface, i);
                }

                var placas = _sistema.ObterInterfacesDisponiveis()
                    .ToDictionary(i => i.IdInterface, StringComparer.OrdinalIgnoreCase);
                var pendentes = new List<ConfiguracaoDnsInterface>();
                var mudouPlaca = false;
                foreach (var (id, original) in alvos)
                {
                    try
                    {
                        if (!placas.TryGetValue(id, out var atual))
                            throw new InvalidOperationException("interface indisponível para restauração");
                        if (!PlanejadorRedeDns.EhConfiguracaoValida(original))
                            throw new InvalidDataException("configuração DNS original inválida");
                        if (PlanejadorRedeDns.ConfiguracaoEquivalente(atual, original))
                            continue;

                        _sistema.RestaurarDnsInterface(original with { Indice = atual.Indice });
                        mudouPlaca = true;
                        alterou = true;
                        var lida = _sistema.ObterInterfacesDisponiveis().FirstOrDefault(i =>
                            string.Equals(i.IdInterface, id, StringComparison.OrdinalIgnoreCase));
                        if (lida is null || !PlanejadorRedeDns.ConfiguracaoEquivalente(lida, original))
                            throw new InvalidOperationException("o Windows não confirmou a configuração DNS original");
                    }
                    catch (Exception e)
                    {
                        erros++;
                        pendentes.Add(original);
                        _log($"dns-rede: restauração pendente para {original.Nome}: {e.Message}.");
                    }
                }

                // Não importar de volta placas já liberadas na próxima tentativa.
                if (pendentes.Count > 0)
                {
                    if (coord is not null) SalvarCoordenacao(coord with { Interfaces = pendentes });
                    if (manifesto is not null) SalvarManifesto(manifesto with { Interfaces = pendentes });
                    if (backup is not null) GravarJsonAtomico(_caminhoBackup, backup with { Interfaces = pendentes });
                    if (mudouPlaca) _sistema.LimparCacheDns();
                    return;
                }
                if (mudouPlaca) _sistema.LimparCacheDns();

                if (File.Exists(_caminhoCoordenacao)) File.Delete(_caminhoCoordenacao);
                if (manifesto is not null)
                {
                    manifesto = manifesto with { Interfaces = [] };
                    SalvarManifestoOuApagar(manifesto);
                }
            });
        }
        catch (Exception e)
        {
            erros++;
            _log($"dns-rede: falha ao restaurar DNS das placas: {e.Message}");
        }

        if (erros == 0 && !File.Exists(_caminhoManifesto))
        {
            if (File.Exists(_caminhoBackup))
            {
                try { File.Delete(_caminhoBackup); }
                catch (IOException ex) { erros++; _log($"dns-rede: falha ao remover backup: {ex.Message}"); }
            }
        }

        return new(alterou, erros);
    }

    private ManifestoDnsData NovoManifestoVazio() =>
        new() { Versao = VersaoSchema, Ambiente = AmbienteAtual, GrupoFirewall = _config.NomeGrupoFirewall };

    private ManifestoDnsData? CarregarManifesto()
    {
        if (!File.Exists(_caminhoManifesto)) return null;
        try
        {
            var m = JsonSerializer.Deserialize<ManifestoDnsData>(File.ReadAllText(_caminhoManifesto, Encoding.UTF8))
                ?? throw new JsonException("manifesto DNS nulo");
            if (m.Versao != VersaoSchema || m.Ambiente != AmbienteAtual || m.GrupoFirewall != _config.NomeGrupoFirewall)
                throw new InvalidDataException("manifesto DNS incompatível com ambiente.");
            return m;
        }
        catch (Exception e) when (e is JsonException or InvalidDataException)
        {
            _log($"dns-manifesto.json inválido ({e.Message}); movendo para .corrompido.");
            Quarentenar(_caminhoManifesto);
            return null;
        }
    }

    private BackupDnsData? CarregarBackup()
    {
        if (!File.Exists(_caminhoBackup)) return null;
        try
        {
            var b = JsonSerializer.Deserialize<BackupDnsData>(File.ReadAllText(_caminhoBackup, Encoding.UTF8))
                ?? throw new JsonException("backup DNS nulo");
            if (b.Versao != VersaoSchema || b.Ambiente != AmbienteAtual || b.GrupoFirewall != _config.NomeGrupoFirewall)
                throw new InvalidDataException("backup DNS incompatível com ambiente.");
            return b;
        }
        catch (Exception e) when (e is JsonException or InvalidDataException)
        {
            _log($"dns-manifesto.backup.json inválido ({e.Message}); movendo para .corrompido.");
            Quarentenar(_caminhoBackup);
            return null;
        }
    }

    private BackupDnsData GarantirBackup(BackupDnsData? atual, IReadOnlyList<ConfiguracaoDnsInterface> interfaces)
    {
        if (atual is not null && atual.Interfaces.Count >= interfaces.Count) return atual;
        var merged = (atual?.Interfaces ?? []).ToDictionary(i => i.IdInterface, StringComparer.OrdinalIgnoreCase);
        foreach (var i in interfaces) merged.TryAdd(i.IdInterface, i);
        var proximo = new BackupDnsData
        {
            Versao = VersaoSchema,
            Ambiente = AmbienteAtual,
            GrupoFirewall = _config.NomeGrupoFirewall,
            Interfaces = [.. merged.Values.OrderBy(i => i.Indice)]
        };
        GravarJsonAtomico(_caminhoBackup, proximo);
        return proximo;
    }

    private CoordenacaoDnsData? CarregarCoordenacao()
    {
        if (!File.Exists(_caminhoCoordenacao)) return null;
        try
        {
            var c = JsonSerializer.Deserialize<CoordenacaoDnsData>(File.ReadAllText(_caminhoCoordenacao, Encoding.UTF8))
                ?? throw new JsonException("coordenação DNS nula");
            if (c.Versao != VersaoSchema) throw new InvalidDataException("versão inválida");
            return c with { AmbientesAtivos = new HashSet<string>(c.AmbientesAtivos ?? [], StringComparer.OrdinalIgnoreCase) };
        }
        catch (Exception e) when (e is JsonException or InvalidDataException)
        {
            Quarentenar(_caminhoCoordenacao);
            return null;
        }
    }

    private void SalvarCoordenacao(CoordenacaoDnsData coord) => GravarJsonAtomico(_caminhoCoordenacao, coord);
    private void SalvarManifesto(ManifestoDnsData manifesto) => GravarJsonAtomico(_caminhoManifesto, manifesto);

    private void SalvarManifestoOuApagar(ManifestoDnsData manifesto)
    {
        if (!manifesto.RegrasFirewallCriadas && manifesto.Interfaces.Count == 0)
        {
            if (File.Exists(_caminhoManifesto)) File.Delete(_caminhoManifesto);
        }
        else
        {
            SalvarManifesto(manifesto);
        }
    }

    private void Quarentenar(string caminho)
    {
        try { File.Move(caminho, caminho + ".corrompido", overwrite: true); }
        catch (IOException ex) { _log($"falha ao quarentenar {caminho}: {ex.Message}"); }
    }

    private static void GravarJsonAtomico<T>(string caminho, T dados)
    {
        var dir = Path.GetDirectoryName(caminho);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var bytes = new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(dados, OpcoesJson));
        var tmp = caminho + ".foco.tmp";
        var criado = false;
        try
        {
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                criado = true;
                fs.Write(bytes);
                fs.Flush(true);
            }
            if (File.Exists(caminho)) File.Replace(tmp, caminho, null);
            else File.Move(tmp, caminho);
        }
        finally
        {
            if (criado && File.Exists(tmp)) try { File.Delete(tmp); } catch { }
        }
    }

    private void ComTravaCoordenacao(Action acao) => ComTravaCoordenacao(() => { acao(); return true; });

    private T ComTravaCoordenacao<T>(Func<T> func)
    {
        var travaArq = _caminhoCoordenacao + ".lock";
        var dir = Path.GetDirectoryName(travaArq);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var sw = Stopwatch.StartNew();
        while (true)
        {
            FileStream fs;
            try
            {
                fs = new FileStream(travaArq, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (sw.Elapsed < TimeSpan.FromSeconds(5))
            {
                Thread.Sleep(25);
                continue;
            }
            catch (IOException e) { throw new TimeoutException($"Timeout ao aguardar trava de coordenação DNS: {e.Message}", e); }
            using (fs) return func();
        }
    }

    private sealed record ManifestoDnsData
    {
        public int Versao { get; init; } = VersaoSchema;
        public string Ambiente { get; init; } = "";
        public string GrupoFirewall { get; init; } = "";
        public bool RegrasFirewallCriadas { get; init; }
        public List<ConfiguracaoDnsInterface> Interfaces { get; init; } = [];
    }

    private sealed record BackupDnsData
    {
        public int Versao { get; init; } = VersaoSchema;
        public string Ambiente { get; init; } = "";
        public string GrupoFirewall { get; init; } = "";
        public List<ConfiguracaoDnsInterface> Interfaces { get; init; } = [];
    }

    private sealed record CoordenacaoDnsData
    {
        public int Versao { get; init; } = VersaoSchema;
        public List<ConfiguracaoDnsInterface> Interfaces { get; init; } = [];
        public HashSet<string> AmbientesAtivos { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    }
}

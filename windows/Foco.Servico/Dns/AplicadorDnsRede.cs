using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Foco.Nucleo;
using Foco.Nucleo.Dns;

namespace Foco.Servico.Dns;

public sealed record ResultadoDnsRede(bool Alterou, int Erros);

/// <summary>
/// Aplica e restaura a configuração DNS das placas de rede (127.0.0.1 / ::1 <-> DHCP ou estático original)
/// e as regras de firewall (FocoBloqueador / FocoBloqueadorDev), com manifesto atômico, backup imutável,
/// coordenação PROD/DEV e falha segura para DHCP caso o sistema fique apontando para loopback sem manifesto.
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
    private bool _limpezaConfirmada;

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
        try
        {
            return ComTravaCoordenacao(() =>
            {
                var coord = CarregarCoordenacao();
                if (coord is not null && coord.AmbientesAtivos.Contains(AmbienteAtual))
                    return true;
                if (coord is not null && coord.AmbientesAtivos.Count > 0)
                    return false;
                return _sistema.ObterInterfacesAtivas().Any(PlanejadorRedeDns.ConfiguracaoTemLoopback);
            });
        }
        catch (TimeoutException)
        {
            return true;
        }
    }

    public ResultadoDnsRede Aplicar()
    {
        ExigirAutorizacaoSeReal();
        _limpezaConfirmada = false;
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
                var originaisPorIndice = (manifesto.Interfaces ?? []).ToDictionary(i => i.Indice);
                if (backup?.Interfaces is not null)
                    foreach (var bi in backup.Interfaces) originaisPorIndice.TryAdd(bi.Indice, bi);
                if (coord.Interfaces is not null)
                    foreach (var ci in coord.Interfaces) originaisPorIndice.TryAdd(ci.Indice, ci);

                var ativas = _sistema.ObterInterfacesAtivas();
                var novasOriginais = false;
                foreach (var iface in ativas)
                {
                    if (!originaisPorIndice.ContainsKey(iface.Indice))
                    {
                        originaisPorIndice[iface.Indice] = PlanejadorRedeDns.SanitizarParaBackup(iface);
                        novasOriginais = true;
                    }
                }

                var listaOriginais = originaisPorIndice.Values.OrderBy(i => i.Indice).ToList();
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
        if (!File.Exists(_caminhoManifesto) && !File.Exists(_caminhoBackup) && _limpezaConfirmada
            && !_sistema.AlgumaRegraFirewallPresente(_config.NomeGrupoFirewall))
        {
            return new(false, 0);
        }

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

                var alvos = new Dictionary<int, ConfiguracaoDnsInterface>();
                foreach (var lista in new[] { coord?.Interfaces, backup?.Interfaces, manifesto?.Interfaces })
                {
                    if (lista is null) continue;
                    foreach (var i in lista) alvos.TryAdd(i.Indice, i);
                }

                var ativas = _sistema.ObterInterfacesAtivas().ToDictionary(i => i.Indice);
                var mudouPlaca = false;

                foreach (var (idx, alvoOrig) in alvos)
                {
                    if (!ativas.TryGetValue(idx, out var atual)) continue;
                    var alvoSeguro = PlanejadorRedeDns.EhConfiguracaoValida(alvoOrig)
                        ? alvoOrig
                        : PlanejadorRedeDns.FallbackDhcpSeguro(atual);
                    if (!PlanejadorRedeDns.ConfiguracaoEquivalente(atual, alvoSeguro))
                    {
                        _sistema.RestaurarDnsInterface(alvoSeguro);
                        mudouPlaca = true;
                        alterou = true;
                    }
                }

                // Falha segura (R4): qualquer placa ainda apontando para 127.0.0.1/::1 sem registro no manifesto volta a DHCP
                foreach (var atual in ativas.Values)
                {
                    if (!alvos.ContainsKey(atual.Indice) && PlanejadorRedeDns.ConfiguracaoTemLoopback(atual))
                    {
                        _sistema.RestaurarDnsInterface(PlanejadorRedeDns.FallbackDhcpSeguro(atual));
                        mudouPlaca = true;
                        alterou = true;
                        _log($"dns-rede: interface {atual.Nome} estava em loopback sem manifesto; restaurada para DHCP.");
                    }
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
            if (erros == 0) _limpezaConfirmada = true;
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
        var merged = (atual?.Interfaces ?? []).ToDictionary(i => i.Indice);
        foreach (var i in interfaces) merged.TryAdd(i.Indice, i);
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
            try
            {
                using var fs = new FileStream(travaArq, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                return func();
            }
            catch (IOException) when (sw.Elapsed < TimeSpan.FromSeconds(5)) { Thread.Sleep(25); }
            catch (IOException e) { throw new TimeoutException($"Timeout ao aguardar trava de coordenação DNS: {e.Message}", e); }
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

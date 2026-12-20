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
        try { return ComTravaCoordenacao(Pendente); }
        catch (Exception e)
        {
            _log($"dns-rede: inventário pendente: {e.Message}");
            return true;
        }
    }

    private bool Pendente()
    {
        ExigirAutorizacaoSeReal();
        return File.Exists(_caminhoManifesto) || File.Exists(_caminhoBackup)
            || _sistema.AlgumaRegraFirewallPresente(_config.NomeGrupoFirewall)
            || CarregarCoordenacao()?.AmbientesAtivos.Contains(AmbienteAtual) == true;
    }

    public ResultadoDnsRede Aplicar() => Executar(AplicarSobTrava);
    public ResultadoDnsRede Reverter() => Executar(ReverterSobTrava);

    private ResultadoDnsRede Executar(Func<ResultadoDnsRede> operacao)
    {
        ExigirAutorizacaoSeReal();
        try { return ComTravaCoordenacao(operacao); }
        catch (Exception e)
        {
            _log($"dns-rede: operação pendente: {e.Message}");
            return new(false, 1);
        }
    }

    private ResultadoDnsRede AplicarSobTrava()
    {
        var backup = CarregarBackup();
        var lido = CarregarManifesto();
        var manifesto = lido ?? NovoManifestoVazio();
        var alterou = false;
        var erros = 0;

        // 1. Trocar DNS das placas ativas para 127.0.0.1 / ::1 salvando originais antes
        try
        {
            var existente = CarregarCoordenacao();
            var coord = existente ?? new CoordenacaoDnsData();
            if (coord.AmbientesAtivos.Any(outro => !string.Equals(outro, AmbienteAtual, StringComparison.OrdinalIgnoreCase)))
            {
                _log("dns-rede: outro ambiente ainda não devolveu as interfaces. Aplicação adiada.");
                return new(false, 1);
            }
            var originaisPorGuid = Originais(existente, backup, manifesto);
            ConferirReplicas(existente, backup, lido, originaisPorGuid);
            var ativas = _sistema.ObterInterfacesAtivas();
            var novasOriginais = false;
            foreach (var iface in ativas)
            {
                if (!PlanejadorRedeDns.EhConfiguracaoValida(iface))
                    throw new InvalidDataException("Configuração DNS da placa inválida.");
                if (!originaisPorGuid.TryGetValue(iface.IdInterface, out var anterior))
                {
                    originaisPorGuid[iface.IdInterface] = iface;
                    novasOriginais = true;
                    continue;
                }
                if (!PlanejadorRedeDns.EhConfiguracaoValida(anterior))
                    throw new InvalidDataException("Original DNS inválido.");
                var escolha = PlanejadorRedeDns.SemFiltro(iface, anterior);
                // Uma família temporariamente desativada ainda pode voltar com o filtro.
                if (!iface.Ipv4Suportado && anterior.Ipv4Suportado)
                    escolha = escolha with { Ipv4Suportado = true, Ipv4Dhcp = anterior.Ipv4Dhcp, ServidoresIpv4 = anterior.ServidoresIpv4 };
                if (!iface.Ipv6Suportado && anterior.Ipv6Suportado)
                    escolha = escolha with { Ipv6Suportado = true, Ipv6Dhcp = anterior.Ipv6Dhcp, ServidoresIpv6 = anterior.ServidoresIpv6 };
                if (!PlanejadorRedeDns.ConfiguracaoEquivalente(escolha, anterior))
                {
                    originaisPorGuid[iface.IdInterface] = escolha;
                    novasOriginais = true;
                }
            }

            var listaOriginais = originaisPorGuid.Values.OrderBy(i => i.Indice).ToList();
            if (novasOriginais || backup is null || !coord.AmbientesAtivos.Contains(AmbienteAtual))
            {
                backup = SalvarBackup(listaOriginais);
                manifesto = manifesto with { Interfaces = listaOriginais };
                SalvarManifesto(manifesto);
                coord = coord with
                {
                    Interfaces = listaOriginais,
                    AmbientesAtivos = [.. coord.AmbientesAtivos, AmbienteAtual],
                    Parciais = []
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
        }
        catch (Exception e)
        {
            erros++;
            _log($"dns-rede: falha ao redirecionar DNS das placas: {e.Message}");
        }

        if (erros > 0)
        {
            var reversao = ReverterSobTrava();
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

    private ResultadoDnsRede ReverterSobTrava()
    {
        ExigirAutorizacaoSeReal();
        if (!Pendente()) return new(false, 0);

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
            var coord = CarregarCoordenacao();
            var restantes = coord is null
                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(coord.AmbientesAtivos.Where(a => !string.Equals(a, AmbienteAtual, StringComparison.OrdinalIgnoreCase)),
                    StringComparer.OrdinalIgnoreCase);

            // Sem prova de transferência, manter pendência até obter exclusividade.
            foreach (var outro in restantes)
            {
                var cfg = outro switch
                {
                    "Dev" => ConfigServico.Dev,
                    "Producao" => ConfigServico.Producao,
                    _ => throw new InvalidDataException("Ambiente DNS desconhecido.")
                };
                if (_sistema.AlgumaRegraFirewallPresente(cfg.NomeGrupoFirewall)
                    || (_sistema is SistemaDnsRedeWindows && !ParadoOuAusente(cfg.NomeServico)))
                    throw new IOException("Coordenação DNS concorrente sem entrega confirmada.");
            }
            var alvos = Originais(coord, backup, manifesto);
            ConferirReplicas(coord, backup, manifesto, alvos);
            coord = new CoordenacaoDnsData
            {
                AmbientesAtivos = [AmbienteAtual], Interfaces = [.. alvos.Values],
                Parciais = coord?.Parciais ?? []
            };
            SalvarCoordenacao(coord);
            var placas = _sistema.ObterInterfacesDisponiveis()
                .ToDictionary(i => i.IdInterface, StringComparer.OrdinalIgnoreCase);
            var pendentes = new List<ConfiguracaoDnsInterface>();
            var mudouPlaca = false;
            foreach (var (id, original) in alvos.ToArray())
            {
                try
                {
                    if (!placas.TryGetValue(id, out var atual))
                        throw new InvalidOperationException("interface indisponível para restauração");
                    if (!PlanejadorRedeDns.EhConfiguracaoValida(original))
                        throw new InvalidDataException("configuração DNS original inválida");
                    if (!PlanejadorRedeDns.ConfiguracaoEquivalente(atual, original))
                    {
                        // Um prefixo da lista original também pode ser escolha de terceiros.
                        // Só completar uma escrita parcial observada logo após nossa própria tentativa.
                        var destino = PlanejadorRedeDns.SemFiltro(atual, original);
                        if (coord.Parciais.Any(i => PlanejadorRedeDns.ConfiguracaoEquivalente(atual, i))
                            && MudancaCompativel(atual, original)
                            && atual.Ipv4Suportado == original.Ipv4Suportado && atual.Ipv6Suportado == original.Ipv6Suportado)
                            destino = original with { Indice = atual.Indice };
                        coord.Parciais.RemoveAll(i => string.Equals(i.IdInterface, id, StringComparison.OrdinalIgnoreCase));
                        if (!PlanejadorRedeDns.ConfiguracaoEquivalente(atual, destino))
                        {
                            _sistema.RestaurarAlteradas(atual, destino);
                            mudouPlaca = true;
                            alterou = true;
                            var lida = _sistema.ObterInterfacesDisponiveis().FirstOrDefault(i =>
                                string.Equals(i.IdInterface, id, StringComparison.OrdinalIgnoreCase));
                            if (lida is null || !PlanejadorRedeDns.ConfiguracaoEquivalente(lida, destino))
                            {
                                if (lida != null && PlanejadorRedeDns.ConfiguracaoEquivalente(destino, original)
                                    && PlanejadorRedeDns.EstaApontandoParaFiltroLocal(atual) && MudancaCompativel(lida, original))
                                    coord.Parciais.Add(lida);
                                throw new InvalidOperationException("o Windows não confirmou a configuração DNS original");
                            }
                        }
                        if (!PlanejadorRedeDns.ConfiguracaoEquivalente(destino, original))
                            throw new InvalidDataException("Família ausente ou DNS divergente. Preservada possível escolha posterior.");
                    }
                }
                catch (Exception e)
                {
                    erros++;
                    pendentes.Add(original);
                    _log($"dns-rede: restauração pendente para {original.Nome}: {e.Message}.");
                    continue;
                }
                alvos.Remove(id);
                SalvarCoordenacao(coord with { Interfaces = [.. alvos.Values] });
            }

            // Não importar de volta placas já liberadas na próxima tentativa.
            if (pendentes.Count > 0)
            {
                if (coord is not null) SalvarCoordenacao(coord with { Interfaces = pendentes });
                if (manifesto is not null) SalvarManifesto(manifesto with { Interfaces = pendentes });
                if (backup is not null) GravarJsonAtomico(_caminhoBackup, backup with { Interfaces = pendentes });
                if (mudouPlaca) _sistema.LimparCacheDns();
                return new(alterou, erros);
            }
            if (mudouPlaca) _sistema.LimparCacheDns();

            if (manifesto is not null)
            {
                manifesto = manifesto with { Interfaces = [] };
                SalvarManifestoOuApagar(manifesto);
            }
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

        if (erros == 0) File.Delete(_caminhoCoordenacao);
        return new(alterou, erros);
    }

    private void ConferirReplicas(CoordenacaoDnsData? coord, BackupDnsData? backup,
        ManifestoDnsData? manifesto, Dictionary<string, ConfiguracaoDnsInterface> alvos)
    {
        if (coord is null)
        {
            if ((backup is null && File.Exists(_caminhoBackup)) ||
                (File.Exists(_caminhoManifesto) && manifesto is null))
                throw new InvalidDataException("Originais DNS ilegíveis sem coordenação confiável.");
            return;
        }

        // Réplicas antigas nunca autorizam nova escrita. Se a placa omitida ainda aponta
        // ao filtro, porém, também não podemos encerrar a recuperação silenciosamente.
        var omitidas = Originais(null, backup, manifesto).Values
            .Where(i => !alvos.ContainsKey(i.IdInterface)).ToArray();
        if (omitidas.Length == 0) return;
        var atuais = _sistema.ObterInterfacesDisponiveis();
        foreach (var anterior in omitidas)
        {
            var atual = atuais.FirstOrDefault(i =>
                string.Equals(i.IdInterface, anterior.IdInterface, StringComparison.OrdinalIgnoreCase));
            if (atual != null && PlanejadorRedeDns.EstaApontandoParaFiltroLocal(atual)
                && !PlanejadorRedeDns.ConfiguracaoEquivalente(atual, anterior))
                throw new InvalidDataException("Placa ainda no filtro fora da coordenação DNS.");
        }
    }

    private static bool MudancaCompativel(ConfiguracaoDnsInterface atual, ConfiguracaoDnsInterface original)
    {
        // Uma família pode ter voltado parcialmente enquanto a outra ainda usa o filtro.
        static bool Parcial(string[] servidores, string[] anteriores) =>
            servidores.Length > 0 && servidores.SequenceEqual(anteriores.Take(servidores.Length),
                StringComparer.OrdinalIgnoreCase);
        var local4 = atual.Ipv4Suportado && !atual.Ipv4Dhcp && atual.ServidoresIpv4.SequenceEqual(["127.0.0.1"]);
        var local6 = atual.Ipv6Suportado && !atual.Ipv6Dhcp && atual.ServidoresIpv6.SequenceEqual(["::1"]);
        return (local4 || local6)
            && (!atual.Ipv4Suportado || local4 || (atual.Ipv4Dhcp == original.Ipv4Dhcp
                && (atual.Ipv4Dhcp || Parcial(atual.ServidoresIpv4, original.ServidoresIpv4))))
            && (!atual.Ipv6Suportado || local6 || (atual.Ipv6Dhcp == original.Ipv6Dhcp
                && (atual.Ipv6Dhcp || Parcial(atual.ServidoresIpv6, original.ServidoresIpv6))));
    }

    private static bool ParadoOuAusente(string nome)
    {
        using var servico = new System.ServiceProcess.ServiceController(nome);
        try { return servico.Status == System.ServiceProcess.ServiceControllerStatus.Stopped; }
        catch (InvalidOperationException e) when (e.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode: 1060 })
        {
            return true;
        }
    }

    private static Dictionary<string, ConfiguracaoDnsInterface> Originais(
        CoordenacaoDnsData? coord, BackupDnsData? backup, ManifestoDnsData? manifesto)
    {
        // Até apagar as réplicas, inclusive uma lista vazia é autoritativa.
        if (coord != null) return coord.Interfaces.ToDictionary(i => i.IdInterface, StringComparer.OrdinalIgnoreCase);
        var lista = new Dictionary<string, ConfiguracaoDnsInterface>(StringComparer.OrdinalIgnoreCase);
        foreach (var i in backup?.Interfaces ?? []) lista.TryAdd(i.IdInterface, i);
        foreach (var i in manifesto?.Interfaces ?? []) lista.TryAdd(i.IdInterface, i);
        return lista;
    }

    private ManifestoDnsData NovoManifestoVazio() =>
        new() { Versao = VersaoSchema, Ambiente = AmbienteAtual, GrupoFirewall = _config.NomeGrupoFirewall };

    private ManifestoDnsData? CarregarManifesto()
    {
        if (!File.Exists(_caminhoManifesto)) return null;
        try
        {
            var m = JsonSerializer.Deserialize<ManifestoDnsData>(LerJson(_caminhoManifesto))
                ?? throw new JsonException("manifesto DNS nulo");
            if (m.Versao != VersaoSchema || m.Ambiente != AmbienteAtual || m.GrupoFirewall != _config.NomeGrupoFirewall)
                throw new InvalidDataException("manifesto DNS incompatível com ambiente.");
            return m;
        }
        catch (Exception e) when (e is JsonException or InvalidDataException)
        {
            _log($"dns-manifesto.json inválido ({e.Message}). Preservando evidência.");
            if (File.Exists(_caminhoCoordenacao)) Quarentenar(_caminhoManifesto);
            return null;
        }
    }

    private BackupDnsData? CarregarBackup()
    {
        if (!File.Exists(_caminhoBackup)) return null;
        try
        {
            var b = JsonSerializer.Deserialize<BackupDnsData>(LerJson(_caminhoBackup))
                ?? throw new JsonException("backup DNS nulo");
            if (b.Versao != VersaoSchema || b.Ambiente != AmbienteAtual || b.GrupoFirewall != _config.NomeGrupoFirewall)
                throw new InvalidDataException("backup DNS incompatível com ambiente.");
            return b;
        }
        catch (Exception e) when (e is JsonException or InvalidDataException)
        {
            _log($"dns-manifesto.backup.json inválido ({e.Message}). Preservando evidência.");
            if (File.Exists(_caminhoCoordenacao)) Quarentenar(_caminhoBackup);
            return null;
        }
    }

    private BackupDnsData SalvarBackup(IReadOnlyList<ConfiguracaoDnsInterface> interfaces)
    {
        var proximo = new BackupDnsData
        {
            Versao = VersaoSchema,
            Ambiente = AmbienteAtual,
            GrupoFirewall = _config.NomeGrupoFirewall,
            Interfaces = [.. interfaces.OrderBy(i => i.Indice)]
        };
        GravarJsonAtomico(_caminhoBackup, proximo);
        return proximo;
    }

    private CoordenacaoDnsData? CarregarCoordenacao()
    {
        // Uma coordenação ilegível não equivale a uma instalação antiga sem arquivo.
        // Movê-la para quarentena faria a próxima tentativa confiar em réplicas obsoletas.
        string json;
        try { json = LerJson(_caminhoCoordenacao); }
        catch (FileNotFoundException) { return null; }

        var c = JsonSerializer.Deserialize<CoordenacaoDnsData>(json)
            ?? throw new JsonException("coordenação DNS nula");
        if (c.Versao != VersaoSchema || c.Interfaces is null || c.AmbientesAtivos is null
            || c.AmbientesAtivos.Count == 0 || c.AmbientesAtivos.Any(a => a is not ("Dev" or "Producao")))
            throw new InvalidDataException("Coordenação DNS inválida. Preservar os originais para conferência.");
        return c with { AmbientesAtivos = new HashSet<string>(c.AmbientesAtivos, StringComparer.OrdinalIgnoreCase) };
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

    private string LerJson(string caminho)
    {
        var tempo = Stopwatch.StartNew();
        while (true)
        {
            try { return File.ReadAllText(caminho, Encoding.UTF8); }
            catch (IOException e) when ((e.HResult & 0xffff) is 32 or 33 && tempo.ElapsedMilliseconds < 500)
            {
                _log($"dns-rede: {Path.GetFileName(caminho)} ocupado após {tempo.ElapsedMilliseconds} ms; repetindo leitura.");
                Thread.Sleep(25);
            }
        }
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
            catch (IOException) when (sw.Elapsed < TimeSpan.FromSeconds(30))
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
        [System.Text.Json.Serialization.JsonRequired]
        public int Versao { get; init; } = VersaoSchema;
        [System.Text.Json.Serialization.JsonRequired]
        public List<ConfiguracaoDnsInterface> Interfaces { get; init; } = [];
        [System.Text.Json.Serialization.JsonRequired]
        public HashSet<string> AmbientesAtivos { get; init; } = new(StringComparer.OrdinalIgnoreCase);
        public List<ConfiguracaoDnsInterface> Parciais { get; init; } = [];
    }
}
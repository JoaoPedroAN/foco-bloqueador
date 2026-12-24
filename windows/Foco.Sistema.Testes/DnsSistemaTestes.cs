using static Foco.Sistema.Testes.PoliticasSistemaTestes;
using Foco.Nucleo;
using Foco.Nucleo.Cotas;
using Foco.Nucleo.Dns;
using Foco.Servico;
using Foco.Servico.Dns;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

/// <summary>
/// W09 no runner descartável: valida filtro DNS local (UDP/TCP 53 em 127.0.0.1), lista pornô externa (StevenBlack),
/// busca segura (www.google.com -> forcesafesearch.google.com), firewall (grupo FocoBloqueadorDev bloqueando 8.8.8.8:53 e DoT 853),
/// e restauração exata do DNS original das placas e remoção das regras de firewall fora da sessão (R4).
/// NUNCA roda no notebook ([FatoSistema]).
/// </summary>
[Collection("Sistema")]
public class DnsSistemaTestes : IClassFixture<ServicoFixture>
{
    private readonly ServicoFixture _s;
    public DnsSistemaTestes(ServicoFixture s) => _s = s;

    private static string GrupoFirewall => ConfigServico.Dev.NomeGrupoFirewall;
    private static string CaminhoManifestoDns => Path.Combine(ConfigServico.Dev.PastaDados, "dns-manifesto.json");

    private static IReadOnlyList<ConfiguracaoDnsInterface> CapturarDnsAtualDasPlacas() =>
        new SistemaDnsRedeWindows().ObterInterfacesAtivas();

    private static string LerConfigEfetivaDns()
    {
        var comando = "-NoProfile -Command \"$ErrorActionPreference = 'Stop'; " +
            "$dns = Get-DnsClientServerAddress | Sort-Object InterfaceIndex,AddressFamily | Select-Object InterfaceIndex,AddressFamily,ServerAddresses; " +
            "$registro = Get-DnsClient | Sort-Object InterfaceIndex | Select-Object InterfaceIndex,RegisterThisConnectionsAddress,UseSuffixWhenRegistering; " +
            "@{dns=@($dns); registro=@($registro)} | ConvertTo-Json -Depth 5 -Compress\"";
        var (codigo, saida) = Executar("powershell.exe", comando);
        Assert.True(codigo == 0, saida);
        return saida.Trim();
    }

    private static void RestaurarRedeEmergencia(IReadOnlyList<ConfiguracaoDnsInterface> originais)
    {
        try
        {
            var sys = new SistemaDnsRedeWindows();
            sys.RemoverRegrasFirewall(GrupoFirewall);
            foreach (var iface in originais)
                sys.RestaurarDnsInterface(iface);
            sys.LimparCacheDns();
        }
        catch { }
    }

    private async Task GarantirFimLimpoAsync(IReadOnlyList<ConfiguracaoDnsInterface> originais)
    {
        try
        {
            await _s.EsperarSemBloqueioAsync();
            Assert.True(EsperarAte(() => !File.Exists(CaminhoManifestoDns)
                && !new SistemaDnsRedeWindows().AlgumaRegraFirewallPresente(GrupoFirewall), TimeSpan.FromSeconds(15)),
                "A limpeza de DNS, manifesto e firewall não foi confirmada.");
        }
        catch
        {
            ServicoFixture.CopiarLogDoServico("w09-limpeza-falhou.log");
            RestaurarRedeEmergencia(originais);
            throw;
        }
    }
    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public async Task W02_EstudoDuranteRecuperacao()
    {
        var log = Path.Combine(PastaEvidencias!, "estudo.log");
        await _s.UsarListaDeProducao();
        await using var chrome = await CdpSessao.IniciarAsync(Chrome());
        await chrome.EnviarAsync("Network.setCacheDisabled", new { cacheDisabled = true });
        var falhas = new List<string>();

        async Task Paginas(string fase)
        {
            foreach (var host in new[] { "drive.google.com", "pubmed.ncbi.nlm.nih.gov" })
            {
                await chrome.NavegarAsync($"https://{host}/", 3500);
                var pagina = await chrome.LerPaginaAsync();
                var url = new Uri(pagina.Url);
                var acesso = url.Scheme == "https" && chrome.DocumentosHttpOk.Contains(pagina.Url);
                var conteudo = host == "drive.google.com"
                    ? (url.Host is "drive.google.com" or "accounts.google.com" or "workspace.google.com")
                        && pagina.Texto.Contains("Drive", StringComparison.OrdinalIgnoreCase)
                    : url.Host == host && pagina.Texto.Contains("PubMed") && pagina.Texto.Contains("Search");
                var codigo = chrome.DocumentosHttpStatus.GetValueOrDefault(pagina.Url);
                var solicitado = chrome.DocumentosHttpStatus.GetValueOrDefault($"https://{host}/");
                var erroRede = chrome.DocumentosFalhas.ContainsKey($"https://{host}/");
                File.AppendAllText(log, $"{fase} {host} documento={acesso} conteúdo={conteudo} login={url.Host == "accounts.google.com"} " +
                    $"httpInicial={solicitado} httpFinal={codigo} erroRede={erroRede} mesmoHost={url.Host == host}\n");
                if (!acesso || !conteudo) falhas.Add($"{fase} {host}");
            }
        }

        await Paginas("antes");
        await _s.GarantirSessao();
        Assert.True(EsperarAte(() => EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(12)));
        await Paginas("durante");
        var restante = (await _s.Status()).GetProperty("restanteSegundos").GetDouble();
        Assert.True(restante > 5);
        await Task.Delay(TimeSpan.FromSeconds(restante - 4));
        var caminho = Path.Combine(Directory.GetParent(ConfigServico.Dev.PastaDados)!.FullName,
            "FocoCompartilhado", "dns-coordenacao.json.lock");
        var tempo = System.Diagnostics.Stopwatch.StartNew();
        async Task Sondar()
        {
            while (tempo.Elapsed.TotalSeconds < 30)
            {
                var inicio = tempo.ElapsedMilliseconds;
                var dns = false;
                var ok = false;
                using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try
                {
                    const string host = "example.com";
                    var ips = await System.Net.Dns.GetHostAddressesAsync(host, prazo.Token);
                    dns = ips.Length > 0 && ips.All(ip => !ip.Equals(System.Net.IPAddress.Any)
                        && !ip.Equals(System.Net.IPAddress.IPv6Any) && !System.Net.IPAddress.IsLoopback(ip));
                    using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
                    var html = await http.GetStringAsync("https://example.com/", prazo.Token);
                    ok = html.Contains("Example Domain");
                }
                catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Net.Sockets.SocketException)
                {
                    File.AppendAllText(log, e.GetType().Name + Environment.NewLine);
                }
                File.AppendAllText(log, $"{inicio}-{tempo.ElapsedMilliseconds}ms dns={dns} https={ok}\n");
                if (!dns || !ok) falhas.Add($"sonda {inicio}");
                await Task.Delay(2000);
            }
        }

        Task sondas;
        using (File.Open(caminho, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            sondas = Sondar();
            await Task.Delay(14000);
        }
        await sondas;
        await _s.EsperarSemBloqueioAsync();
        Assert.True(EsperarAte(() => !File.Exists(CaminhoManifestoDns) && HashHosts() == _s.HashOriginal, TimeSpan.FromSeconds(15)));
        await Paginas("depois");
        Assert.True(falhas.Count == 0, string.Join(", ", falhas));
    }

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public async Task W09_GoogleNaMesmaAba()
    {
        await _s.UsarListaDeProducao();
        await using var chrome = await CdpSessao.IniciarAsync(Chrome());
        await chrome.EnviarAsync("Network.setCacheDisabled", new { cacheDisabled = true });
        async Task<string> Ler(string fase)
        {
            await chrome.NavegarAsync("https://www.google.com/safesearch?hl=en", 3500);
            var pagina = await chrome.LerPaginaAsync();
            await chrome.SalvarScreenshotAsync($"google-{fase}.png");
            var r = await chrome.EnviarAsync("Runtime.evaluate", new
            {
                expression = """
                    [...document.querySelectorAll('input[type=radio]:checked,[role=radio][aria-checked=true]')]
                     .filter(e => !e.disabled && e.getAttribute('aria-disabled') !== 'true')
                     .map(e => e.value || e.getAttribute('aria-label') || e.textContent.trim()).join(',')
                    """,
                returnByValue = true
            });
            var escolha = r.GetProperty("result").GetProperty("result").GetProperty("value").GetString();
            var texto = pagina.Texto.Replace('\u2019', '\'');
            var confirma = pagina.Url.StartsWith("https://www.google.com/safesearch", StringComparison.Ordinal)
                && chrome.DocumentosHttpOk.Contains(pagina.Url) && texto.Contains("SafeSearch");
            var travado = texto.Contains("can't change your SafeSearch setting", StringComparison.OrdinalIgnoreCase);
            var estado = !confirma ? "inconclusivo" :
                travado && texto.Contains("Filtering on") ? "imposto" :
                !travado && !string.IsNullOrWhiteSpace(escolha) ? "editável" : "inconclusivo";
            File.AppendAllText(Path.Combine(PastaEvidencias!, "google.log"), $"{fase} {estado}\n");
            return estado == "editável" ? estado + escolha : estado;
        }

        var antes = await Ler("antes");
        await _s.GarantirSessao();
        Assert.True(EsperarAte(() => EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(15)));
        var durante = await Ler("durante");
        await _s.EsperarSemBloqueioAsync();
        Assert.True(EsperarAte(() => !File.Exists(CaminhoManifestoDns), TimeSpan.FromSeconds(15)));
        var depois = await Ler("depois");
        Assert.StartsWith("editável", antes);
        Assert.Equal("imposto", durante);
        Assert.Equal(antes, depois);
    }

    internal static string EstadoBing(string texto, string marcado)
    {
        var imposto = texto.Contains("requires a strict Bing SafeSearch setting", StringComparison.OrdinalIgnoreCase);
        if (marcado == "adlt_set_moderate" && !imposto) return "Moderate";
        if (marcado == "adlt_set_strict" || (imposto && marcado == "")) return "Strict";
        return "Inconclusivo";
    }

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public async Task W09_TransportesEContencao()
    {
        var pasta = PastaEvidencias ?? throw new InvalidOperationException();
        var arquivo = Path.Combine(pasta, "transportes.log");
        string Provar(string fase)
        {
            var r = Executar("python", $"\"{Path.Combine(RaizDoRepositorio(), "ferramentas", "testes", "transportes.py")}\" {fase}", 18000);
            Assert.True(r.Codigo == 0, r.Saida);
            File.AppendAllText(arquivo, r.Saida);
            return r.Saida;
        }
        await _s.UsarListaDeProducao();
        await using var chrome = await CdpSessao.IniciarAsync(Chrome());
        async Task<string?> Bing(string fase)
        {
            await chrome.NavegarAsync("https://www.bing.com/account/general?setlang=en-US");
            var pagina = await chrome.LerPaginaAsync();
            await chrome.SalvarScreenshotAsync($"bing-{fase}.png");
            var r = await chrome.EnviarAsync("Runtime.evaluate", new
            {
                expression = "[...document.querySelectorAll('input[type=radio]:checked')].map(e=>e.id).filter(id=>id.startsWith('adlt_set_')).join(',')",
                returnByValue = true
            });
            var selecao = r.GetProperty("result").GetProperty("result").GetProperty("value").GetString();
            var estado = pagina.Url.StartsWith("https://www.bing.com/account/general", StringComparison.OrdinalIgnoreCase)
                && chrome.DocumentosHttpOk.Contains(pagina.Url) && selecao is not null
                ? EstadoBing(pagina.Texto, selecao) : "Inconclusivo";
            File.AppendAllText(arquivo, $"Bing {fase} estado={estado} seleção={selecao}\n");
            return estado;
        }
        var inicial = await Bing("antes");
        var antes = Provar("antes");
        await _s.GarantirSessao();
        Assert.True(EsperarAte(() => new SistemaDnsRedeWindows().RegrasFirewallAtivas(GrupoFirewall, _s.Exe!), TimeSpan.FromSeconds(15)));
        var durante = Provar("durante");
        var ativo = await Bing("durante");
        var segundos = (await _s.Status()).GetProperty("restanteSegundos").GetDouble();
        Assert.True(segundos > 4);
        await Task.Delay(TimeSpan.FromSeconds(segundos - 3));
        var tempo = System.Diagnostics.Stopwatch.StartNew();
        var caminho = Path.Combine(Directory.GetParent(ConfigServico.Dev.PastaDados)!.FullName,
            "FocoCompartilhado", "dns-coordenacao.json.lock");
        using var trava = File.Open(caminho, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var ultimo = 0L;
        var maior = 0L;
        var sucessos = 0;
        var falhas = 0;
        var externas = new List<Task<string>>();
        while (tempo.Elapsed.TotalSeconds < 32)
        {
            if (tempo.Elapsed.TotalSeconds >= 14) trava.Dispose();
            if (externas.Count == 0 || externas[^1].IsCompleted)
            {
                var inicio = tempo.ElapsedMilliseconds;
                externas.Add(Task.Run(() =>
                {
                    var resposta = Executar("powershell.exe",
                        "-NoProfile -Command \"Resolve-DnsName example.com -Type A -Server 8.8.8.8 -NoHostsFile -DnsOnly -QuickTimeout -ErrorAction Stop\"", 5000);
                    return $"{inicio}-{tempo.ElapsedMilliseconds}ms externo={resposta.Codigo}";
                }));
            }
            var local = Executar("powershell.exe",
                "-NoProfile -Command \"Clear-DnsClientCache; (Resolve-DnsName example.com -Type A -DnsOnly -ErrorAction Stop).IPAddress\"", 5000);
            var instante = tempo.ElapsedMilliseconds;
            if (local.Codigo == 0 && local.Saida.Split(['\r','\n']).Any(ip => System.Net.IPAddress.TryParse(ip, out var a) && !a.Equals(System.Net.IPAddress.Any)))
            {
                sucessos++;
                maior = Math.Max(maior, instante - ultimo);
                ultimo = instante;
            }
            else falhas++;
            File.AppendAllText(arquivo, $"{instante}ms sistema={local.Codigo}\n");
            await Task.Delay(250);
        }
        File.AppendAllLines(arquivo, await Task.WhenAll(externas));
        File.AppendAllText(arquivo, $"Sucessos={sucessos} falhas={falhas} maior intervalo entre sucessos={maior}ms\n");
        await _s.EsperarSemBloqueioAsync();
        var depois = Provar("depois");
        var final = await Bing("depois");
        // Medir eventual liberação tardia sem converter a falha inicial em sucesso.
        for (var i = 1; final != "Moderate" && i <= 4; i++)
        {
            await Task.Delay(5000);
            var nova = await Bing($"reteste-{i}");
            File.AppendAllText(arquivo, $"Reteste {i} em {tempo.ElapsedMilliseconds}ms desde início da contenção.\n");
            if (nova == "Moderate") break;
        }
        var falhasProva = new List<string>();
        if (sucessos <= 2 || falhas != 0) falhasProva.Add("resolução do sistema");
        if (!durante.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains("Local=forcado"))
            falhasProva.Add("filtro local");
        if (inicial != "Moderate" || ativo != "Strict" || final != "Moderate") falhasProva.Add("Bing Moderate/Strict/Moderate");
        foreach (var tipo in new[] { "UDP53", "TCP53", "TCP853", "UDP853", "DoH", "DoH2" })
        {
            bool Tem(string fase, string valor) =>
                fase.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains(tipo + "=" + valor);
            if (!Tem(antes, "resposta") || !Tem(depois, "resposta") ||
                !(Tem(durante, "Timeout") || Tem(durante, "TimeoutError") || Tem(durante, "PermissionError10013")))
                falhasProva.Add(tipo);
        }
        Assert.True(falhasProva.Count == 0, string.Join(", ", falhasProva));
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Dns_DominioDaListaPorno_Bloqueado()
    {
        var originais = CapturarDnsAtualDasPlacas();
        try
        {
            await _s.UsarListaDeProducao();
            // Amostra da categoria adulta na revisão fixada. Somente consulta DNS.
            const string dominioPorno = "pornhub.com";
            var upd = await _s.Enviar(new { cmd = "atualizar-listas" });
            Assert.True(upd.GetProperty("ok").GetBoolean(), upd.ToString());
            Assert.True(File.Exists(ConfigServico.Dev.ArquivoListaPorno));
            var fonte = ListaPornoStevenBlack.Analisar(File.ReadAllBytes(ConfigServico.Dev.ArquivoListaPorno),
                ListaPornoStevenBlack.Sha256Padrao);
            Assert.True(fonte.Valida, fonte.Erro);
            Assert.Contains(dominioPorno, fonte.Dominios);
            var padrao = ListaPadrao.Carregar(false);
            var regrasSemExterna = new RegrasFiltroDns(padrao, null, padrao);
            var regrasComExterna = new RegrasFiltroDns(padrao, fonte.Dominios, padrao);
            // Domínio de pornografia explícita conhecido já é bloqueado localmente mesmo sem lista externa (Camada 4).
            Assert.Equal(AcaoFiltroDns.Bloquear, regrasSemExterna.Decidir(dominioPorno).Acao);
            Assert.Equal(AcaoFiltroDns.Bloquear, regrasComExterna.Decidir(dominioPorno).Acao);
            // Prova de que a lista externa StevenBlack também é aplicada pelo filtro DNS local.
            var apenasListaExterna = fonte.Dominios.First(d =>
                Dominios.NormalizarSemRemoverWww(d) is { } h
                && !DominiosEssenciais.Conflita(h)
                && !padrao.Bloqueia(h)
                && !ClassificadorPornografia.EhDominioPornografia(h)
                && regrasSemExterna.Decidir(h).Acao == AcaoFiltroDns.RepassarUpstream);
            Assert.Equal(AcaoFiltroDns.RepassarUpstream, regrasSemExterna.Decidir(apenasListaExterna).Acao);
            Assert.Equal(AcaoFiltroDns.Bloquear, regrasComExterna.Decidir(apenasListaExterna).Acao);
            // Nunca vai para o arquivo hosts do Windows
            Assert.DoesNotContain(dominioPorno, File.ReadAllText(CaminhoHosts));

            await _s.GarantirSessao();
            Assert.True(EsperarAte(() =>
            {
                var r = Executar("powershell.exe", $"-NoProfile -Command \"(Resolve-DnsName {dominioPorno} -Type A -ErrorAction SilentlyContinue).IPAddress\"");
                return r.Codigo == 0 && r.Saida.Contains("0.0.0.0");
            }, TimeSpan.FromSeconds(15)), $"Domínio {dominioPorno} da lista pornô deveria resolver para 0.0.0.0 via filtro DNS local.");

            // Subdomínio e lista ativa também bloqueiam; essenciais continuam resolvendo
            var sub = Executar("powershell.exe", $"-NoProfile -Command \"(Resolve-DnsName sub.{dominioPorno} -Type A -ErrorAction Stop).IPAddress\"");
            Assert.Contains("0.0.0.0", sub.Saida);
            Assert.False(EstaBloqueado("drive.google.com"));
            Assert.False(EstaBloqueado("pubmed.ncbi.nlm.nih.gov"));

            // Atualizar listas deve ser recusado durante sessão ativa
            var updNaSessao = await _s.Enviar(new { cmd = "atualizar-listas" });
            Assert.False(updNaSessao.GetProperty("ok").GetBoolean());
        }
        finally
        {
            await GarantirFimLimpoAsync(originais);
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Dns_GoogleForcaSafeSearch()
    {
        var originais = CapturarDnsAtualDasPlacas();
        try
        {
            await _s.UsarListaDeProducao();
            await _s.GarantirSessao();
            Assert.True(EsperarAte(() =>
            {
                var r = Executar("powershell.exe", "-NoProfile -Command \"Resolve-DnsName www.google.com -Type A -ErrorAction SilentlyContinue | Out-String\"");
                return r.Codigo == 0 && r.Saida.Contains("forcesafesearch.google.com", StringComparison.OrdinalIgnoreCase);
            }, TimeSpan.FromSeconds(15)), "www.google.com deveria redirecionar para forcesafesearch.google.com.");

            var safeIps = Executar("powershell.exe", "-NoProfile -Command \"(Resolve-DnsName forcesafesearch.google.com -Type A -ErrorAction Stop | Where-Object Type -eq 'A').IPAddress\"");
            var googleIps = Executar("powershell.exe", "-NoProfile -Command \"(Resolve-DnsName www.google.com -Type A -ErrorAction Stop | Where-Object Type -eq 'A').IPAddress\"");
            Assert.Equal(0, safeIps.Codigo);
            Assert.Equal(0, googleIps.Codigo);
            var esperados = safeIps.Saida.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Assert.NotEmpty(esperados);
            Assert.Contains(esperados, ip => googleIps.Saida.Contains(ip, StringComparison.Ordinal));

            var bing = Executar("powershell.exe", "-NoProfile -Command \"Resolve-DnsName www.bing.com -Type A -ErrorAction Stop | Out-String\"");
            Assert.Equal(0, bing.Codigo);
            Assert.Contains("strict.bing.com", bing.Saida, StringComparison.OrdinalIgnoreCase);

            Registrar("03-recurso-funcionando.png",
                "nslookup instagram.com; nslookup www.google.com; nslookup www.bing.com; Get-NetFirewallRule -Group '" + GrupoFirewall + "' | Format-Table Name,Enabled,Direction,Action");

            await using var chrome = await CdpSessao.IniciarAsync(Chrome());
            await chrome.NavegarAsync("https://www.google.com/safesearch?hl=en");
            var pagina = await chrome.LerPaginaAsync();
            await chrome.SalvarScreenshotAsync("03b-chrome-busca-segura.png");
            Assert.True(Uri.TryCreate(pagina.Url, UriKind.Absolute, out var uri) && uri.Host == "www.google.com",
                "O Chrome não chegou às preferências públicas de busca segura do Google.");
            Assert.Contains("SafeSearch", pagina.Texto, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Filtering on", pagina.Texto, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("can't change your SafeSearch setting", pagina.Texto.Replace('\u2019', '\''), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await GarantirFimLimpoAsync(originais);
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Dns_ServidorExternoBloqueadoPeloFirewall()
    {
        var originais = CapturarDnsAtualDasPlacas();
        try
        {
            await _s.UsarListaDeProducao();
            const string consultaExterna = "-NoProfile -Command \"Resolve-DnsName example.com -Server 8.8.8.8 -DnsOnly -NoHostsFile -QuickTimeout -ErrorAction Stop\"";
            var antes = Executar("powershell.exe", consultaExterna);
            Assert.True(antes.Codigo == 0, $"DNS externo indisponível antes da sessão: {antes.Saida}");

            await _s.GarantirSessao();
            var motivo = "";
            Assert.True(EsperarAte(() => new SistemaDnsRedeWindows().VerificarRegras(GrupoFirewall, _s.Exe!, out motivo),
                TimeSpan.FromSeconds(15)), $"Firewall não confirmado. {motivo}");

            // Servidor externo (8.8.8.8) tem de falhar pelo firewall durante a sessão
            var ext = Executar("powershell.exe", consultaExterna);
            Assert.NotEqual(0, ext.Codigo);

            // Consulta local (via 127.0.0.1) para domínio livre funciona normalmente
            var local = Executar("powershell.exe", "-NoProfile -Command \"Resolve-DnsName example.com -Type A -ErrorAction Stop\"");
            Assert.Equal(0, local.Codigo);

            await _s.EsperarSemBloqueioAsync();
            Assert.True(EsperarAte(() => !new SistemaDnsRedeWindows().AlgumaRegraFirewallPresente(GrupoFirewall), TimeSpan.FromSeconds(15)));
            var depois = Executar("powershell.exe", consultaExterna);
            Assert.True(depois.Codigo == 0, $"DNS externo indisponível após a sessão: {depois.Saida}");
        }
        finally
        {
            await GarantirFimLimpoAsync(originais);
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Dns_FimRestauraConfiguracaoOriginal()
    {
        var originais = CapturarDnsAtualDasPlacas();
        Assert.NotEmpty(originais);
        var originalEfetivo = LerConfigEfetivaDns();
        try
        {
            await _s.UsarListaDeProducao();
            await _s.GarantirSessao();

            Assert.True(EsperarAte(() =>
            {
                var ativas = CapturarDnsAtualDasPlacas();
                return ativas.All(i => !i.Ipv4Suportado || i.ServidoresIpv4.SequenceEqual(["127.0.0.1"]));
            }, TimeSpan.FromSeconds(15)), "Placas ativas deveriam apontar DNS para 127.0.0.1 durante a sessão.");

            // Aguarda término da sessão DEV (1 min)
            await _s.EsperarSemBloqueioAsync();

            Assert.True(EsperarAte(() => !new SistemaDnsRedeWindows().AlgumaRegraFirewallPresente(GrupoFirewall) && !File.Exists(CaminhoManifestoDns), TimeSpan.FromSeconds(15)),
                "Regras de firewall e manifesto DNS devem sumir fora da sessão (R4).");

            Assert.Equal(originalEfetivo, LerConfigEfetivaDns());
            var atuais = CapturarDnsAtualDasPlacas();
            foreach (var orig in originais)
            {
                var atual = atuais.Single(a => a.IdInterface == orig.IdInterface);
                Assert.Equal(orig.Ipv4Dhcp, atual.Ipv4Dhcp);
                Assert.Equal(orig.ServidoresIpv4, atual.ServidoresIpv4);
                Assert.Equal(orig.Ipv6Dhcp, atual.Ipv6Dhcp);
                Assert.Equal(orig.ServidoresIpv6, atual.ServidoresIpv6);
            }

            var normal = Executar("powershell.exe", "-NoProfile -Command \"Resolve-DnsName example.com -Type A -ErrorAction Stop\"");
            Assert.Equal(0, normal.Codigo);
            var ext = Executar("powershell.exe", "-NoProfile -Command \"Resolve-DnsName example.com -Server 8.8.8.8 -DnsOnly -ErrorAction Stop\"");
            Assert.Equal(0, ext.Codigo);
        }
        finally
        {
            await GarantirFimLimpoAsync(originais);
        }
    }
}

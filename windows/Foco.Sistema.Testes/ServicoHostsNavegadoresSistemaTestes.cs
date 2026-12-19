using System.Diagnostics;
using Foco.Servico;
using static Foco.Sistema.Testes.PoliticasSistemaTestes;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

public partial class ServicoSistemaTestes
{
    private sealed record NavegacaoW04(bool DocumentoValido, string Diagnostico, bool FalhaDeResolucao = false);
    private sealed record NavegadorW04(string Nome,
        Func<string, CancellationToken, Task<NavegacaoW04>> Navegar,
        Func<string, Task> Capturar);

    [FatoSistema, Trait("Categoria", "Sistema")]
    public Task Servico_W04_HostsBloqueiaELiberaMesmosNavegadoresEm15s() =>
        ExecutarEnsaioHostsNavegadoresAsync(incluirChromium: true, incluirFirefoxPreAberto: false, incluirFirefoxDurante: true);

    [FatoSistema, Trait("Categoria", "HostsFirefoxExperimental")]
    public Task Servico_W04_HostsFirefoxPreAberto_BloqueiaELiberaEm15s() =>
        ExecutarEnsaioHostsNavegadoresAsync(incluirChromium: false, incluirFirefoxPreAberto: true, incluirFirefoxDurante: false, prefixoLog: "w04-hosts-exp");

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task W04_AlvoVisitadoNosQuatro() =>
        ExecutarEnsaioHostsNavegadoresAsync(true, true, false, "w04-quatro", visitarAlvo: true);

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task W04_FirefoxTresPerfis() =>
        ExecutarEnsaioHostsNavegadoresAsync(false, true, true, "w04-perfis", compararPerfis: true);

    private async Task ExecutarEnsaioHostsNavegadoresAsync(
        bool incluirChromium, bool incluirFirefoxPreAberto, bool incluirFirefoxDurante, string prefixoLog = "w04-hosts", bool visitarAlvo = false, bool compararPerfis = false)
    {
        const string alvo = "example.org";
        const string controle = "github.com";
        const string urlControle = "https://github.com/robots.txt";
        const string urlAlvo = "https://example.org/";
        await _s.UsarListaDeProducao();
        Assert.True(EsperarAte(() => HashHosts() == _s.HashOriginal, TimeSpan.FromSeconds(10)));
        Assert.False(EstaBloqueado(alvo));
        Assert.False(EstaBloqueado(controle));

        var exeFirefox = Path.Combine(Assert.Single(AplicadorPoliticas.LocalizarDiretoriosFirefoxInstalados()), "firefox.exe");
        var pasta = Directory.CreateTempSubdirectory("foco-w04-hosts-");
        CdpSessao? chrome = null;
        CdpSessao? edge = null;
        CdpSessao? brave = null;
        FirefoxBidi? firefox = null;
        FirefoxBidi? visitou = null;
        FirefoxBidi? firefoxDurante = null;
        try
        {
            var abertos = new List<NavegadorW04>();
            if (incluirChromium)
            {
                chrome = await CdpSessao.IniciarAsync(Chrome());
                edge = await CdpSessao.IniciarAsync(Edge());
                await chrome.EnviarAsync("Network.setCacheDisabled", new { cacheDisabled = true });
                await edge.EnviarAsync("Network.setCacheDisabled", new { cacheDisabled = true });
                abertos.Add(Chromium("chrome", chrome));
                abertos.Add(Chromium("edge", edge));
            }
            if (incluirFirefoxPreAberto)
            {
                firefox = await FirefoxBidi.IniciarAsync(exeFirefox, pasta.FullName);
                abertos.Add(Firefox("firefox", firefox));
            }

            await Task.WhenAll(abertos.Select(n => ConferirAcesso(n, urlControle, "antes", prefixoLog)));
            if (compararPerfis)
            {
                visitou = await FirefoxBidi.IniciarAsync(exeFirefox, pasta.FullName);
                var perfil = Firefox("visitou", visitou);
                await ConferirAcesso(perfil, urlControle, "antes", prefixoLog);
                await ConferirAcesso(perfil, urlAlvo, "preaberto", prefixoLog);
                abertos.Add(perfil);
            }
            if (visitarAlvo)
            {
                var exe = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData }
                    .Select(p => Path.Combine(Environment.GetFolderPath(p), @"BraveSoftware\Brave-Browser\Application\brave.exe"))
                    .FirstOrDefault(File.Exists) ?? throw new FileNotFoundException("Brave ausente");
                brave = await CdpSessao.IniciarAsync(exe);
                await brave.EnviarAsync("Network.setCacheDisabled", new { cacheDisabled = true });
                abertos.Add(Chromium("brave", brave));
                await Task.WhenAll(abertos.Select(n => ConferirAcesso(n, urlAlvo, "preaberto", prefixoLog)));
            }
            var resposta = await _s.Enviar(new { cmd = "iniciar-sessao", segundos = 60 });
            Assert.True(resposta.GetProperty("ok").GetBoolean(), resposta.ToString());
            var restanteInicial = resposta.GetProperty("status").GetProperty("restanteSegundos").GetDouble();
            Assert.InRange(restanteInicial, 0.1, 60);

            var adicao = await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "Dominio", valor = alvo });
            Assert.True(adicao.GetProperty("ok").GetBoolean(), adicao.ToString());
            Assert.True(EstaBloqueado(alvo));
            Assert.False(EstaBloqueado(controle));
            Assert.False(File.Exists(Manifesto));

            var todos = new List<NavegadorW04>(abertos);
            if (incluirFirefoxDurante)
            {
                firefoxDurante = await FirefoxBidi.IniciarAsync(exeFirefox, pasta.FullName);
                todos.Add(Firefox("firefox-durante", firefoxDurante));
            }

            var bloqueios = await Task.WhenAll(todos.Select(async navegador =>
            {
                var resultado = await RegistrarEtapa(navegador, urlAlvo, "bloqueado", prefixoLog);
                await ConferirAcesso(navegador, urlControle, "controle-ativo", prefixoLog);
                return (navegador.Nome, Resultado: resultado);
            }));

            // O status é calculado entre o envio e a resposta, e arredondado a um décimo.
            // Usar o instante mais cedo possível preserva o limite de 15 s, inclusive a espera pelo hosts.
            var cronometro = Stopwatch.StartNew();
            var status = await _s.Status();
            Assert.True(status.GetProperty("ativa").GetBoolean());
            var restante = status.GetProperty("restanteSegundos").GetDouble();
            Assert.InRange(restante, 0.1, 60);
            var fim = TimeSpan.FromSeconds(restante - 0.05);
            SalvarLogW04($"{prefixoLog}-tempo.log",
                [$"Restante do serviço: {restante:F1}s; resposta do status: {cronometro.Elapsed.TotalSeconds:F3}s.",
                    $"Prazo de 15s contado da estimativa mais cedo: {fim.TotalSeconds:F3}s após consultar status."]);
            var ate = fim + TimeSpan.FromSeconds(15);
            if (fim > cronometro.Elapsed) await Task.Delay(fim - cronometro.Elapsed);
            await Task.WhenAll(todos.Select(n => ConferirLiberacao(n, urlAlvo, cronometro, fim, ate, prefixoLog)));
            Assert.False((await _s.Status()).GetProperty("ativa").GetBoolean());
            Assert.Equal(_s.HashOriginal, HashHosts());
            Assert.False(EstaBloqueado(alvo));
            Assert.False(File.Exists(Manifesto));
            Assert.All(bloqueios, bloqueio => Assert.True(!bloqueio.Resultado.DocumentoValido && bloqueio.Resultado.FalhaDeResolucao,
                $"{bloqueio.Nome} (bloqueado): {bloqueio.Resultado.Diagnostico}"));
        }
        finally
        {
            if (visitou is not null) await visitou.DisposeAsync();
            if (firefoxDurante is not null) await firefoxDurante.DisposeAsync();
            if (firefox is not null) await firefox.DisposeAsync();
            if (brave is not null) await brave.DisposeAsync();
            if (edge is not null) await edge.DisposeAsync();
            if (chrome is not null) await chrome.DisposeAsync();
            await ExcluirPerfisAsync(pasta);
        }
    }

    internal static async Task ExcluirPerfisAsync(DirectoryInfo pasta)
    {
        // O Firefox pode liberar o arquivo SQLite pouco depois de fechar a janela.
        for (var tentativa = 0; ; tentativa++)
        {
            try
            {
                pasta.Delete(recursive: true);
                return;
            }
            catch (IOException ex) when (ex.HResult == unchecked((int)0x80070020) && tentativa < 20)
            {
                await Task.Delay(100);
            }
        }
    }

    private static string NovaUrl(string endereco) => $"{endereco}?foco={Guid.NewGuid():N}";

    private static async Task ConferirAcesso(NavegadorW04 navegador, string endereco, string etapa, string prefixoLog)
    {
        var resultado = await RegistrarEtapa(navegador, endereco, etapa, prefixoLog);
        Assert.True(resultado.DocumentoValido, $"{navegador.Nome} ({etapa}): {resultado.Diagnostico}");
    }

    private static async Task<NavegacaoW04> RegistrarEtapa(NavegadorW04 navegador, string endereco, string etapa, string prefixoLog)
    {
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            var resultado = await navegador.Navegar(NovaUrl(endereco), limite.Token);
            SalvarLogW04($"{prefixoLog}-{navegador.Nome}-{etapa}.log", [resultado.Diagnostico]);
            return resultado;
        }
        finally
        {
            await navegador.Capturar($"{prefixoLog}-{navegador.Nome}-{etapa}.png");
        }
    }

    private static async Task ConferirLiberacao(NavegadorW04 navegador, string alvo, Stopwatch tempo, TimeSpan fim, TimeSpan ate, string prefixoLog)
    {
        var log = new List<string>();
        try
        {
            while (ate - tempo.Elapsed is { Ticks: > 0 } saldo)
            {
                var limiteTentativa = saldo < TimeSpan.FromSeconds(5) ? saldo : TimeSpan.FromSeconds(5);
                using var limite = new CancellationTokenSource(limiteTentativa);
                try
                {
                    var resultado = await navegador.Navegar(NovaUrl(alvo), limite.Token);
                    var desdeFim = tempo.Elapsed - fim;
                    log.Add($"+{desdeFim.TotalSeconds:F3}s: {resultado.Diagnostico}");
                    if (resultado.DocumentoValido && tempo.Elapsed <= ate) return;
                    if (ate - tempo.Elapsed is { Ticks: > 0 } restante)
                        await Task.Delay(restante < TimeSpan.FromMilliseconds(150) ? restante : TimeSpan.FromMilliseconds(150));
                }
                catch (OperationCanceledException) when (limite.IsCancellationRequested)
                {
                    log.Add($"+{(tempo.Elapsed - fim).TotalSeconds:F3}s: tentativa esgotada");
                    if (tempo.Elapsed >= ate) break;
                }
            }
            // A falha já ocorreu. Medir a recuperação tardia sem reiniciar o navegador
            // e sem mudar a nota do teste de 15 segundos.
            if (prefixoLog == "w04-quatro")
            {
                log.Add("Prazo de 15s reprovado. Medição adicional.");
                using var coleta = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                try
                {
                    var ips = await System.Net.Dns.GetHostAddressesAsync(new Uri(alvo).Host, coleta.Token);
                    var externo = ips.Length > 0 && ips.All(ip => !System.Net.IPAddress.IsLoopback(ip)
                        && !ip.Equals(System.Net.IPAddress.Any) && !ip.Equals(System.Net.IPAddress.IPv6Any));
                    log.Add($"+{(tempo.Elapsed - fim).TotalSeconds:F3}s: sistema com destino externo={externo}");
                    while (!coleta.IsCancellationRequested)
                    {
                        await Task.Delay(2000, coleta.Token);
                        var tardio = await navegador.Navegar(NovaUrl(alvo), coleta.Token);
                        log.Add($"+{(tempo.Elapsed - fim).TotalSeconds:F3}s: {tardio.Diagnostico}");
                        if (tardio.DocumentoValido) break;
                    }
                }
                catch (Exception e)
                {
                    log.Add($"Medição adicional interrompida por {e.GetType().Name}");
                }
            }
            Assert.Fail($"{navegador.Nome} não liberou {alvo} na mesma aba em até 15 s. {string.Join(Environment.NewLine, log)}");
        }
        finally
        {
            SalvarLogW04($"{prefixoLog}-{navegador.Nome}-liberacao.log", log);
            // Uma navegação cancelada pode encerrar o socket. O diagnóstico acima continua registrado.
            try { await navegador.Capturar($"{prefixoLog}-{navegador.Nome}-liberacao.png"); }
            catch (Exception e) when (e is System.Net.WebSockets.WebSocketException or InvalidOperationException or OperationCanceledException)
            {
                SalvarLogW04($"{prefixoLog}-{navegador.Nome}-captura.log", [e.Message]);
            }
        }
    }

    private static NavegadorW04 Chromium(string nome, CdpSessao cdp) => new(nome,
        async (url, ct) =>
        {
            cdp.FalhasRede.Clear();
            cdp.DocumentosHttpOk.Clear();
            cdp.DocumentosHttpStatus.Clear();
            cdp.DocumentosFalhas.Clear();
            var resposta = await cdp.EnviarAsync("Page.navigate", new { url }, ct);
            if (resposta.GetProperty("result").TryGetProperty("errorText", out var erro))
            {
                var motivo = erro.GetString();
                return new(false, $"{url}: {motivo}",
                    motivo is "net::ERR_ADDRESS_INVALID" or "net::ERR_NAME_NOT_RESOLVED" or "net::ERR_CONNECTION_REFUSED");
            }

            while (true)
            {
                var pagina = await cdp.LerPaginaAsync(ct);
                if (cdp.DocumentosHttpStatus.TryGetValue(url, out var status))
                {
                    if (status is >= 200 and < 300)
                    {
                        if (pagina.Url == url && !string.IsNullOrWhiteSpace(pagina.Texto))
                            return new(true, $"{url}: HTTP {status} e documento com texto na URL solicitada");
                    }
                    else
                    {
                        return new(false, $"{url}: HTTP {status}");
                    }
                }
                if (cdp.DocumentosFalhas.TryGetValue(url, out var falha))
                {
                    return new(false, $"{url}: {falha}",
                        falha is "net::ERR_ADDRESS_INVALID" or "net::ERR_NAME_NOT_RESOLVED" or "net::ERR_CONNECTION_REFUSED");
                }
                await Task.Delay(50, ct);
            }
        },
        cdp.SalvarScreenshotAsync);

    private static NavegadorW04 Firefox(string nome, FirefoxBidi firefox) => new(nome,
        async (url, ct) =>
        {
            var resposta = await firefox.NavegarAsync(url, ct);
            if (resposta.GetProperty("type").GetString() == "error")
            {
                var mensagem = resposta.GetProperty("message").GetString() ?? "";
                var falhaDns = mensagem.Contains("NS_ERROR_UNKNOWN_HOST", StringComparison.Ordinal)
                    || mensagem.Contains("NS_ERROR_CONNECTION_REFUSED", StringComparison.Ordinal);
                return new(false, $"{url}: {mensagem}", falhaDns);
            }

            if (nome == "piloto" && (await firefox.UrlAtualAsync(ct)).StartsWith("moz-extension:", StringComparison.Ordinal))
                return new(false, "Ainda na página interna da extensão");
            var documento = await firefox.LerDocumentoAsync(ct);
            var documentoValido = resposta.GetProperty("result").GetProperty("url").GetString() == url
                && documento.Url == url && documento.Status is >= 200 and < 300 && documento.TemTexto;
            return new(documentoValido,
                $"{url}: URL final={documento.Url}; HTTP {documento.Status}; documento com texto={documento.TemTexto}; rede={documento.Rede}");
        },
        firefox.SalvarScreenshotAsync);
}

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
    public async Task Servico_W04_HostsBloqueiaELiberaMesmosNavegadoresEm15s()
    {
        const string alvo = "example.org";
        const string controle = "example.com";
        await _s.UsarListaDeProducao();
        Assert.True(EsperarAte(() => HashHosts() == _s.HashOriginal, TimeSpan.FromSeconds(10)));
        Assert.False(EstaBloqueado(alvo));
        Assert.False(EstaBloqueado(controle));

        var exeFirefox = Path.Combine(Assert.Single(AplicadorPoliticas.LocalizarDiretoriosFirefoxInstalados()), "firefox.exe");
        var pasta = Directory.CreateTempSubdirectory("foco-w04-hosts-");
        try
        {
            await using var chrome = await CdpSessao.IniciarAsync(Chrome());
            await using var edge = await CdpSessao.IniciarAsync(Edge());
            await using var firefox = await FirefoxBidi.IniciarAsync(exeFirefox, pasta.FullName);
            await chrome.EnviarAsync("Network.setCacheDisabled", new { cacheDisabled = true });
            await edge.EnviarAsync("Network.setCacheDisabled", new { cacheDisabled = true });
            NavegadorW04[] abertos =
                [Chromium("chrome", chrome), Chromium("edge", edge), Firefox("firefox", firefox)];

            await Task.WhenAll(abertos.Select(n => ConferirEtapa(n, controle, "antes", bloqueado: false)));
            // example.org ainda nunca foi visitado nestes processos. A página de controle usa outro domínio.
            var resposta = await _s.Enviar(new { cmd = "iniciar-sessao", segundos = 60 });
            Assert.True(resposta.GetProperty("ok").GetBoolean(), resposta.ToString());
            var restanteInicial = resposta.GetProperty("status").GetProperty("restanteSegundos").GetDouble();
            Assert.InRange(restanteInicial, 0.1, 60);

            var adicao = await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "Dominio", valor = alvo });
            Assert.True(adicao.GetProperty("ok").GetBoolean(), adicao.ToString());
            Assert.True(EstaBloqueado(alvo));
            Assert.False(EstaBloqueado(controle));
            Assert.False(File.Exists(Manifesto));

            await using var firefoxDurante = await FirefoxBidi.IniciarAsync(exeFirefox, pasta.FullName);
            NavegadorW04[] todos = [..abertos, Firefox("firefox-durante", firefoxDurante)];
            await Task.WhenAll(todos.Select(async n =>
            {
                await ConferirEtapa(n, alvo, "bloqueado", bloqueado: true);
                await ConferirEtapa(n, controle, "controle-ativo", bloqueado: false);
            }));
            // O status é calculado entre o envio e a resposta, e arredondado a um décimo.
            // Usar o instante mais cedo possível preserva o limite de 15 s, inclusive a espera pelo hosts.
            var cronometro = Stopwatch.StartNew();
            var status = await _s.Status();
            Assert.True(status.GetProperty("ativa").GetBoolean());
            var restante = status.GetProperty("restanteSegundos").GetDouble();
            Assert.InRange(restante, 0.1, 60);
            var fim = TimeSpan.FromSeconds(restante - 0.05);
            SalvarLogW04("w04-hosts-tempo.log",
                [$"Restante do serviço: {restante:F1}s; resposta do status: {cronometro.Elapsed.TotalSeconds:F3}s.",
                    $"Prazo de 15s contado da estimativa mais cedo: {fim.TotalSeconds:F3}s após consultar status."]);
            var ate = fim + TimeSpan.FromSeconds(15);
            if (fim > cronometro.Elapsed) await Task.Delay(fim - cronometro.Elapsed);
            await Task.WhenAll(todos.Select(n => ConferirLiberacao(n, alvo, cronometro, fim, ate)));
            Assert.False((await _s.Status()).GetProperty("ativa").GetBoolean());
            Assert.Equal(_s.HashOriginal, HashHosts());
            Assert.False(EstaBloqueado(alvo));
            Assert.False(File.Exists(Manifesto));
        }
        finally
        {
            pasta.Delete(recursive: true);
        }
    }

    private static string NovaUrl(string dominio) => $"https://{dominio}/?foco={Guid.NewGuid():N}";

    private static async Task ConferirEtapa(NavegadorW04 navegador, string dominio, string etapa, bool bloqueado)
    {
        var log = new List<string>();
        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var resultado = await navegador.Navegar(NovaUrl(dominio), limite.Token);
            log.Add(resultado.Diagnostico);
            Assert.True(resultado.DocumentoValido == !bloqueado,
                $"{navegador.Nome} ({etapa}): {resultado.Diagnostico}");
            if (bloqueado) Assert.True(resultado.FalhaDeResolucao, resultado.Diagnostico);
        }
        finally
        {
            SalvarLogW04($"w04-hosts-{navegador.Nome}-{etapa}.log", log);
            await navegador.Capturar($"w04-hosts-{navegador.Nome}-{etapa}.png");
        }
    }

    private static async Task ConferirLiberacao(NavegadorW04 navegador, string alvo, Stopwatch tempo, TimeSpan fim, TimeSpan ate)
    {
        var log = new List<string>();
        try
        {
            while (ate - tempo.Elapsed is { Ticks: > 0 } saldo)
            {
                using var limite = new CancellationTokenSource(saldo);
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
                    log.Add($"+{(tempo.Elapsed - fim).TotalSeconds:F3}s: prazo esgotado durante a navegação");
                    break;
                }
            }
            Assert.Fail($"{navegador.Nome} não liberou {alvo} na mesma aba em até 15 s. {string.Join(Environment.NewLine, log)}");
        }
        finally
        {
            SalvarLogW04($"w04-hosts-{navegador.Nome}-liberacao.log", log);
            // Uma navegação cancelada pode encerrar o socket. O diagnóstico acima continua registrado.
            try { await navegador.Capturar($"w04-hosts-{navegador.Nome}-liberacao.png"); }
            catch (Exception e) when (e is System.Net.WebSockets.WebSocketException or InvalidOperationException or OperationCanceledException)
            {
                SalvarLogW04($"w04-hosts-{navegador.Nome}-captura.log", [e.Message]);
            }
        }
    }

    private static NavegadorW04 Chromium(string nome, CdpSessao cdp) => new(nome,
        async (url, ct) =>
        {
            cdp.DocumentosHttpOk.Clear();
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
                if (pagina.Url == url && !string.IsNullOrWhiteSpace(pagina.Texto)
                    && cdp.DocumentosHttpOk.Contains(url))
                    return new(true, $"{url}: HTTP 2xx e documento com texto na URL solicitada");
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

            var documento = await firefox.LerDocumentoAsync(ct);
            var documentoValido = resposta.GetProperty("result").GetProperty("url").GetString() == url
                && documento.Url == url && documento.Status is >= 200 and < 300 && documento.TemTexto;
            return new(documentoValido,
                $"{url}: URL final={documento.Url}; HTTP {documento.Status}; documento com texto={documento.TemTexto}");
        },
        firefox.SalvarScreenshotAsync);
}

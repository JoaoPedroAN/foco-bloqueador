using System.Diagnostics;
using static Foco.Sistema.Testes.PoliticasSistemaTestes;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

public partial class ServicoSistemaTestes
{
    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_Chrome() => CicloChromium("chrome", Path.Combine(RaizDoRepositorio(), "chrome-win64", "chrome.exe"));

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_Edge() => CicloChromium("edge", Edge());

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_Brave() => CicloChromium("brave",
        new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData }
            .Select(p => Path.Combine(Environment.GetFolderPath(p), @"BraveSoftware\Brave-Browser\Application\brave.exe"))
            .First(File.Exists));

    private async Task CicloChromium(string nome, string exe)
    {
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        void Log(string msg) => File.AppendAllText(Path.Combine(PastaEvidencias!, "chromium.log"), $"{nome}: {msg}\n");
        await _s.UsarListaDeProducao();
        await using var cdp = await CdpSessao.IniciarAsync(exe, piloto: true);
        var navegador = Chromium(nome, cdp);
        async Task<string?> Js(string js) =>
            (await cdp.EnviarAsync("Runtime.evaluate", new { expression = js, returnByValue = true }))
            .GetProperty("result").GetProperty("result").GetProperty("value").GetString();
        const string drive = "https://drive.google.com/robots.txt";
        async Task Abrir(string url)
        {
            using var ct = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try
            {
                var resultado = await navegador.Navegar(url, ct.Token);
                Assert.True(resultado.DocumentoValido, resultado.Diagnostico);
                if (url == drive) Assert.Contains("User-agent:", (await cdp.LerPaginaAsync(ct.Token)).Texto, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                Log($"{new Uri(url).Host}: HTTP={cdp.DocumentosHttpStatus.GetValueOrDefault(url)} falha={cdp.DocumentosFalhas.GetValueOrDefault(url)}");
            }
        }
        const string alvo = "https://example.org/";
        Log(FileVersionInfo.GetVersionInfo(exe).ProductVersion!);
        Assert.True(EsperarAte(() => Process.GetProcessesByName("Foco.PonteFirefox").Length == 1, TimeSpan.FromSeconds(12)),
            "O navegador não iniciou a ponte nativa.");
        await Abrir(drive);
        await Abrir(NovaUrl(alvo));
        await Js("""
            window.v=document.createElement('video'); v.muted=v.loop=true;
            v.src='https://mdn.github.io/shared-assets/videos/flower.webm';
            document.body.append(v); window.quadros=0;
            function contar(){window.quadros++; v.requestVideoFrameCallback(contar);}
            v.requestVideoFrameCallback(contar); v.play().catch(()=>{}); 'ok'
            """);
        await Task.Delay(4000);
        var antes = int.Parse((await Js("String(window.quadros)"))!);
        Log($"antes={antes}, pontes={Process.GetProcessesByName("Foco.PonteFirefox").Length}");
        Assert.True(antes >= 5);
        Assert.Single(Process.GetProcessesByName("Foco.PonteFirefox"));
        await _s.GarantirSessao();
        var tempo = Stopwatch.StartNew();
        var fim = TimeSpan.FromSeconds((await _s.Status()).GetProperty("restanteSegundos").GetDouble());
        await Task.Delay(2500);
        Assert.True(int.Parse((await Js("String(window.quadros)"))!) >= antes + 5);
        foreach (var valor in new[] { "mdn.github.io", "example.org" })
            Assert.True((await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "Dominio", valor })).GetProperty("ok").GetBoolean());
        await Task.Delay(3000);
        var pausa = await Js("String(window.quadros)");
        await Js("v.play().catch(()=>{}); 'ok'");
        await Task.Delay(2000);
        var depois = await Js("String(window.quadros)");
        Log($"tentativa de retomada={pausa} → {depois}");
        Assert.Equal(pausa, depois);
        Assert.Equal("true", await Js("String(v.paused && !v.hasAttribute('src'))"));
        foreach (var url in new[] { NovaUrl(alvo), "https://www.youtube.com/shorts/", "https://www.instagram.com/reels/" })
        {
            var r = await cdp.EnviarAsync("Page.navigate", new { url });
            var erro = r.GetProperty("result").TryGetProperty("errorText", out var e) ? e.GetString() : "sem erro";
            Log($"{new Uri(url).Host} {erro}");
            Assert.Equal("net::ERR_BLOCKED_BY_CLIENT", erro);
        }
        await Abrir(drive);
        Assert.True((await _s.Status()).GetProperty("ativa").GetBoolean());
        await _s.EsperarSemBloqueioAsync();
        await ConferirLiberacao(navegador, alvo, tempo, fim, fim + TimeSpan.FromSeconds(15), "piloto");
        await Abrir(drive);
        Log("controle público do Drive nas três fases e liberação dentro do prazo");
    }
}

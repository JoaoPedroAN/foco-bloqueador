using System.Diagnostics;
using static Foco.Sistema.Testes.PoliticasSistemaTestes;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

public partial class ServicoSistemaTestes
{
    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_Chrome() => CicloChromium("chrome", Path.Combine(RaizDoRepositorio(), "chrome-win64", "chrome.exe"));

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public async Task P3_AplicativoWeb()
    {
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        const string manifestId = "https://mdn.github.io/pwa-examples/a2hs/index.html";
        void Log(string msg) => File.AppendAllText(Path.Combine(PastaEvidencias!, "aplicativo.log"), msg + "\n");
        await _s.UsarListaDeProducao();
        await using var cdp = await CdpSessao.IniciarAsync(Path.Combine(RaizDoRepositorio(), "chrome-win64", "chrome.exe"), piloto: true, aplicativoWeb: true);
        Assert.True(EsperarAte(() => Process.GetProcessesByName("Foco.PonteFirefox").Length == 1, TimeSpan.FromSeconds(12)));
        async Task<System.Text.Json.JsonElement> Enviar(string metodo, object pedido, string? sessao = null)
        {
            using var ct = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var r = await cdp.EnviarAsync(metodo, pedido, ct.Token, sessao);
            if (r.TryGetProperty("error", out var erro)) throw new InvalidOperationException($"{metodo}: {erro}");
            return r.GetProperty("result");
        }
        await Enviar("PWA.install", new { manifestId, installUrlOrBundleUrl = manifestId });
        try
        {
            await Enviar("PWA.getOsAppState", new { manifestId });
            // PWA.launch retorna a aba; Runtime e Page pertencem ao documento dela.
            await Enviar("PWA.launch", new { manifestId });
            await Task.Delay(5000);
            var paginas = (await Enviar("Target.getTargets", new { })).GetProperty("targetInfos");
            var alvo = paginas.EnumerateArray().Single(p => p.GetProperty("type").GetString() == "page" &&
                p.GetProperty("url").GetString() == manifestId).GetProperty("targetId").GetString();
            var sessao = (await Enviar("Target.attachToTarget", new { targetId = alvo, flatten = true })).GetProperty("sessionId").GetString();
            async Task<bool> Avaliar(string expression) => (await Enviar("Runtime.evaluate", new
            {
                expression,
                returnByValue = true
            }, sessao)).GetProperty("result").GetProperty("value").GetBoolean();
            Task<bool> ExibeImagem() => Avaliar("location.hostname==='mdn.github.io' && [...document.images].some(i => { const r=i.getBoundingClientRect(); return i.naturalWidth>0 && document.elementFromPoint(r.x+r.width/2,r.y+r.height/2)===i; })");
            Task<bool> Protegido() => Avaliar("""
                (() => {
                  const d = document.querySelector('dialog[data-foco="pausa"]:modal');
                  if (!d || !d.textContent.includes('acesso pausado')) return false;
                  const w = document.documentElement.clientWidth, h = document.documentElement.clientHeight;
                  const hit = (x,y) => document.elementFromPoint(x,y) === d;
                  return hit(1,1) && hit(w-2,1) && hit(1,h-2) &&
                    hit(w-2,h-2) && hit(innerWidth/2,innerHeight/2);
                })()
                """);
            Assert.True(await ExibeImagem());
            Log("Aplicativo instalado e aberto com imagem");
            await _s.GarantirSessao();
            var r = await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "Dominio", valor = "mdn.github.io" });
            Assert.True(r.GetProperty("ok").GetBoolean());
            await Task.Delay(3000);
            Log($"dialogo={await Avaliar("!!document.querySelector('dialog[data-foco]:modal')")} standalone={await Avaliar("matchMedia('(display-mode: standalone)').matches")} janela protegida={await Protegido()} controle local={await Avaliar("!!navigator.serviceWorker?.controller")}");
            Assert.True(await Protegido());
            Assert.False(await ExibeImagem());
            await Enviar("Input.dispatchKeyEvent", new { type = "keyDown", key = "Escape", windowsVirtualKeyCode = 27 }, sessao);
            await Enviar("Input.dispatchKeyEvent", new { type = "keyUp", key = "Escape", windowsVirtualKeyCode = 27 }, sessao);
            Assert.True(await Protegido());
            var tentativa = await Enviar("Page.navigate", new { url = manifestId }, sessao);
            await Task.Delay(2000);
            var bloqueado = tentativa.TryGetProperty("errorText", out var tipo) && tipo.GetString() == "net::ERR_BLOCKED_BY_CLIENT";
            var modal = await Protegido();
            var exibiu = await ExibeImagem();
            Log($"rede={bloqueado} modal={modal} imagem durante={exibiu}");
            await cdp.NavegarAsync("https://drive.google.com/robots.txt");
            Assert.Contains("User-agent:", (await cdp.LerPaginaAsync()).Texto, StringComparison.OrdinalIgnoreCase);
            await _s.EsperarSemBloqueioAsync();
            await Task.Delay(4000);
            Assert.False(await Protegido());
            if (modal) Assert.True(await ExibeImagem());
            await Enviar("Page.navigate", new { url = manifestId }, sessao);
            await Task.Delay(4000);
            Assert.True(await ExibeImagem());
            Log("Drive na outra aba e aplicativo após o fim funcionaram");
            Assert.True((bloqueado || modal) && !exibiu);
        }
        finally
        {
            await Enviar("PWA.uninstall", new { manifestId });
            Log("Aplicativo removido");
        }
    }

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_Edge() => CicloChromium("edge", Edge());

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public async Task P3_FluxosEdge()
    {
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        await _s.UsarListaDeProducao();
        await using var cdp = await CdpSessao.IniciarAsync(Edge(), piloto: true);
        Assert.True(EsperarAte(() => Process.GetProcessesByName("Foco.PonteFirefox").Length == 1, TimeSpan.FromSeconds(12)));
        await cdp.NavegarAsync("https://example.org/");
        async Task<string> Js(string expression)
        {
            var r = (await cdp.EnviarAsync("Runtime.evaluate", new { expression, awaitPromise = true, returnByValue = true }))
                .GetProperty("result").GetProperty("result");
            if (r.TryGetProperty("description", out var erro)) throw new InvalidOperationException(erro.GetString());
            return r.GetProperty("value").GetString()!;
        }
        // Duas saídas do mesmo canvas: MediaStream e WebM em segmentos no quadro incorporado.
        await Js("""
            (async () => {
              const f = document.createElement('iframe');
              f.src = '/?incorporado';
              await new Promise(resolve => { f.onload = resolve; document.body.append(f); });
              const d = f.contentDocument, c = d.createElement('canvas'), ctx = c.getContext('2d');
              let i = 0;
              setInterval(() => {
                ctx.clearRect(0, 0, c.width, c.height);
                ctx.fillRect(i++ % c.width, 0, 8, c.height);
              }, 50);
              const stream = c.captureStream(20);
              window.q = [0,0];
              window.videos = q.map((_, n) => {
                const v = d.createElement('video');
                v.muted = true; d.body.prepend(v);
                function contar(){ q[n]++; v.requestVideoFrameCallback(contar); }
                v.requestVideoFrameCallback(contar);
                return v;
              });
              videos[0].srcObject = stream;
              const mse = new MediaSource();
              await new Promise(resolve => {
                mse.onsourceopen = resolve; videos[1].src = URL.createObjectURL(mse);
              });
              const mimeType = 'video/webm;codecs=vp8', buffer = mse.addSourceBuffer(mimeType);
              const gravador = new MediaRecorder(stream, {mimeType});
              gravador.ondataavailable = async e => buffer.appendBuffer(await e.data.arrayBuffer());
              gravador.start(500);
              window.tocar = () => { videos.forEach(v => v.play().catch(()=>{})); return 'ok'; };
              return tocar();
            })()
            """);
        async Task<int[]> Medir(string fase)
        {
            var amostra = await Js("q.join(',')");
            File.AppendAllText(Path.Combine(PastaEvidencias!, "fluxos.log"), $"{fase} (ao vivo,segmentado)={amostra}\n");
            return amostra.Split(',').Select(int.Parse).ToArray();
        }
        await Task.Delay(6500);
        Assert.All(await Medir("antes"), x => Assert.True(x >= 5));
        await _s.GarantirSessao();
        Assert.True((await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "Dominio", valor = "example.org" })).GetProperty("ok").GetBoolean());
        await Task.Delay(3500);
        var pausa = await Medir("pausa");
        await Js("tocar()");
        await Task.Delay(3000);
        var tentativa = await Medir("tentativa");
        Assert.True((await _s.Status()).GetProperty("ativa").GetBoolean());
        await _s.EsperarSemBloqueioAsync();
        await Task.Delay(2000);
        await Js("tocar()");
        await Task.Delay(3500);
        var fim = await Medir("retomada");
        Assert.Equal(pausa, tentativa);
        Assert.All(fim.Zip(tentativa), x => Assert.True(x.First >= x.Second + 5));
    }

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

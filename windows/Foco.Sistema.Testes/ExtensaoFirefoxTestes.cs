using System.Diagnostics;
using Foco.Nucleo;
using Foco.Servico;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

public partial class ServicoSistemaTestes
{
    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_ExtensaoFirefox() => VerificarExtensaoAsync(false);

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_QuedaFirefox() => VerificarExtensaoAsync(true);

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_FontesFirefox() => VerificarExtensaoAsync(false, alternativas: true);

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public async Task P3_YouTubeFirefox()
    {
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        var pasta = Directory.CreateTempSubdirectory("foco-yt-");
        try
        {
            await _s.UsarListaDeProducao();
            var exe = Path.Combine(Assert.Single(AplicadorPoliticas.LocalizarDiretoriosFirefoxInstalados()), "firefox.exe");
            await using var ff = await FirefoxBidi.IniciarAsync(exe, pasta.FullName);
            await ff.InstalarPilotoAsync(Path.Combine(RaizDoRepositorio(), "extensao-firefox"));
            await ff.NavegarAsync("https://www.youtube.com/watch?v=M7lc1UVf-VE");
            Task<string?> Js(string js) => ff.AvaliarTextoAsync(js, default);
            await MedirYouTubeAsync(Js);
        }
        finally
        {
            await _s.EsperarSemBloqueioAsync();
            await ExcluirPerfisAsync(pasta);
        }
    }

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public async Task P3_YouTubeEdge()
    {
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        await _s.UsarListaDeProducao();
        await using var cdp = await PoliticasSistemaTestes.CdpSessao.IniciarAsync(PoliticasSistemaTestes.Edge(), piloto: true);
        Assert.True(EsperarAte(() => Process.GetProcessesByName("Foco.PonteFirefox").Length == 1, TimeSpan.FromSeconds(12)));
        await cdp.NavegarAsync("https://www.youtube.com/watch?v=M7lc1UVf-VE");
        async Task<string?> Js(string js) =>
            (await cdp.EnviarAsync("Runtime.evaluate", new { expression = js, returnByValue = true }))
                .GetProperty("result").GetProperty("result").GetProperty("value").GetString();
        try { await MedirYouTubeAsync(Js); }
        finally { await _s.EsperarSemBloqueioAsync(); }
    }

    private async Task MedirYouTubeAsync(Func<string, Task<string?>> Js)
    {
        async Task<int> Medir(string fase)
        {
            await Js("document.querySelector('video')?.play().catch(()=>{}); 'ok'");
            await Task.Delay(1500);
            var antes = int.Parse((await Js("String(window.quadros)"))!);
            await Task.Delay(3500);
            var depois = int.Parse((await Js("String(window.quadros)"))!);
            var sinais = await Js("""
                JSON.stringify({pronto:v?.readyState, erro:v?.error?.code, pausado:v?.paused,
                aviso:!!document.querySelector('.ytp-error'), login:/sign in to confirm/i.test(document.body.innerText)})
                """);
            File.AppendAllText(Path.Combine(PastaEvidencias!, "youtube.log"), $"{fase}: {antes} → {depois} {sinais}\n");
            Assert.Equal("true", await Js("String(!!window.v && v === document.querySelector('video') && v.isConnected)"));
            return depois - antes;
        }
        await Task.Delay(10000);
        await Js("""
            window.quadros=0; window.v=document.querySelector('video');
            function contar(){window.quadros++; v.requestVideoFrameCallback(contar);}
            if(v){v.muted=true; v.requestVideoFrameCallback(contar);} 'ok'
            """);
        Assert.True(await Medir("antes") >= 5, "Sem reprodução pública de controle");
        await _s.GarantirSessao();
        await Task.Delay(2500);
        Assert.Equal(0, await Medir("durante"));
        Assert.Equal("true", await Js("String(v.paused)"));
        await _s.EsperarSemBloqueioAsync();
        Assert.True(await Medir("depois") >= 5);
    }

    // Somente o auxiliar descartável deste ensaio. O serviço DEV e o Firefox continuam rodando.
    private static FileStream InterromperPonteDoEnsaio()
    {
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        var caminho = Path.Combine(RaizDoRepositorio(), "ponte-dev", "Foco.PonteFirefox.exe");
        using var auxiliar = Assert.Single(Process.GetProcessesByName("Foco.PonteFirefox"));
        Assert.Equal(caminho, auxiliar.MainModule!.FileName, ignoreCase: true);
        var arquivo = Path.Combine(Environment.GetEnvironmentVariable("RUNNER_TEMP")!, "foco.piloto.json");
        var trava = File.Open(arquivo, FileMode.Open, FileAccess.Read, FileShare.None);
        try
        {
            auxiliar.Kill();
            Assert.True(auxiliar.WaitForExit(3000));
            return trava;
        }
        catch
        {
            trava.Dispose();
            throw;
        }
    }

    private async Task VerificarExtensaoAsync(bool interromper, bool alternativas = false)
    {
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        var pasta = Directory.CreateTempSubdirectory("foco-p3-");
        const string alvo = "https://example.org/";
        void Log(string linha) => File.AppendAllText(Path.Combine(PastaEvidencias!, "piloto.log"), linha + "\n");
        try
        {
            await _s.UsarListaDeProducao();
            var exe = Path.Combine(Assert.Single(AplicadorPoliticas.LocalizarDiretoriosFirefoxInstalados()), "firefox.exe");
            await using var ff = await FirefoxBidi.IniciarAsync(exe, pasta.FullName);
            var navegador = Firefox("piloto", ff);
            Task<string?> Js(string js) => ff.AvaliarTextoAsync(js, default);
            async Task Drive(string fase)
            {
                const string url = "https://drive.google.com/robots.txt";
                await ff.EmNovaAbaAsync(url, async () =>
                {
                    var r = await ff.LerDocumentoAsync(default);
                    var ok = r.Url == url && r.Status == 200 && r.TemTexto &&
                        (await ff.LerTextoAsync())?.Contains("User-agent:", StringComparison.OrdinalIgnoreCase) == true;
                    Log($"drive {fase} documento={ok}");
                    Assert.True(ok);
                });
            }
            async Task Video(string fase)
            {
                await Js($"window.alternativas={(alternativas ? "true" : "false")}; 'ok'");
                await Js("""
                    (() => {
                      const v = document.createElement('video');
                      v.muted = v.loop = true;
                      window.original = 'https://mdn.github.io/shared-assets/videos/flower.webm?teste=' + crypto.randomUUID();
                      if (window.alternativas) {
                        for (const src of [window.original, window.original.replace('.webm', '.mp4')]) {
                          const s = document.createElement('source'); s.src = src; v.append(s);
                        }
                      } else v.src = window.original;
                      document.body.append(v);
                      window.quadros = 0;
                      function contar() { window.quadros++; v.requestVideoFrameCallback(contar); }
                      v.requestVideoFrameCallback(contar);
                      v.play().catch(() => {});
                      return 'ok';
                    })()
                    """);
                await Task.Delay(4000);
                var quadros = int.Parse((await Js("String(window.quadros)"))!);
                Log($"vídeo {fase} quadros={quadros}");
                Assert.True(quadros >= 5);
            }

            async Task Adicionar(string valor) =>
                Assert.True((await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "Dominio", valor })).GetProperty("ok").GetBoolean());

            await Adicionar("mdn.github.io");
            await ff.InstalarPilotoAsync(Path.Combine(RaizDoRepositorio(), "extensao-firefox"));
            await Drive("antes");
            Assert.True((await navegador.Navegar(NovaUrl(alvo), default)).DocumentoValido);
            await Video("antes");
            var inicio = Stopwatch.StartNew();
            await _s.GarantirSessao();
            var tempo = Stopwatch.StartNew();
            var restante = (await _s.Status()).GetProperty("restanteSegundos").GetDouble();
            Assert.InRange(restante, 25, 60);
            var fim = TimeSpan.FromSeconds(restante - 0.05);
            var suspenso = alternativas ? "String(document.querySelector('video').getAttribute('src') === '')"
                : "String(!document.querySelector('video').hasAttribute('src'))";
            while (tempo.Elapsed < TimeSpan.FromSeconds(8) && await Js(suspenso) != "true")
                await Task.Delay(150);
            Log($"início até pausa: {inicio.ElapsedMilliseconds} ms");
            Assert.Equal("true", await Js(suspenso));
            var inicial = await Js("String(window.quadros)");
            Assert.Equal("true", await Js("String(document.querySelector('video').paused)"));
            await Js("document.querySelector('video').play().catch(() => {}); 'ok'");
            await Task.Delay(2000);
            var final = await Js("String(window.quadros)");
            Log($"pausa e tentativa de retomada: {inicial} → {final}");
            Assert.Equal(inicial, final);
            Assert.Equal("true", await Js("String(document.querySelector('video').paused)"));
            var livre = NovaUrl(alvo);
            Assert.Equal(livre, await ff.EmNovaAbaAsync(livre, async () =>
            {
                var pagina = await ff.LerDocumentoAsync(default);
                Assert.True(pagina.Status == 200 && pagina.TemTexto);
            }));
            Log("site ainda permitido durante sessão antes da inclusão");
            if (interromper)
            {
                using (InterromperPonteDoEnsaio())
                {
                    await Task.Delay(3000);
                    Assert.Empty(Process.GetProcessesByName("Foco.PonteFirefox"));
                    Assert.Equal(final, await Js("String(window.quadros)"));
                    Log("canal interrompido, vídeo segue pausado");
                }
            }
            await Adicionar("example.org");
            var inclusao = Stopwatch.StartNew();
            await Task.Delay(interromper ? 5000 : 2500);
            var tentativa = NovaUrl(alvo);
            var recebeuAlvo = false;
            await ff.ObservarRespostasAsync(r =>
            {
                if (r.GetProperty("url").GetString() == tentativa && r.GetProperty("status").GetInt32() == 200)
                    recebeuAlvo = true;
            });
            var destino = new Uri(await ff.EmNovaAbaAsync(tentativa));
            Log($"inclusão até conferência: {inclusao.ElapsedMilliseconds} ms");
            Log($"destino={destino.Scheme} aviso={destino.AbsolutePath == "/bloqueado.html"} alvoHTTP200={recebeuAlvo}");
            Assert.Equal("moz-extension", destino.Scheme);
            Assert.Equal("/bloqueado.html", destino.AbsolutePath);
            Assert.False(recebeuAlvo);
            foreach (var site in new[] { "www.youtube.com/shorts/", "www.instagram.com/reels/", "www.tiktok.com/", "t.me/" })
            {
                var aviso = new Uri(await ff.EmNovaAbaAsync("https://" + site));
                Assert.Equal("moz-extension", aviso.Scheme);
                Assert.Equal("/bloqueado.html", aviso.AbsolutePath);
                Log($"lista padrão: {site} interceptado");
            }
            await Drive("durante");
            using var quedaFinal = interromper ? InterromperPonteDoEnsaio() : null;
            var aguardar = fim - tempo.Elapsed - TimeSpan.FromSeconds(2);
            if (aguardar > TimeSpan.Zero) await Task.Delay(aguardar);
            Assert.Equal(final, await Js("String(window.quadros)"));
            Assert.True((await _s.Status()).GetProperty("ativa").GetBoolean());
            if (tempo.Elapsed < fim) await Task.Delay(fim - tempo.Elapsed);
            await _s.EsperarSemBloqueioAsync(TimeSpan.FromSeconds(10));
            Assert.Equal("true", await Js("String(document.querySelector('video').paused)"));
            Assert.Equal("true", await Js(alternativas
                ? "String(document.querySelectorAll('video source').length===2 && !document.querySelector('video').hasAttribute('src') && document.querySelector('source').src===window.original)"
                : "String(document.querySelector('video').src === window.original)"));
            await Js("document.querySelector('video').play().catch(() => {}); 'ok'");
            await Task.Delay(1500);
            var retomada = int.Parse((await Js("String(window.quadros)"))!);
            Log($"mesmo vídeo após liberação: {final} → {retomada}");
            Assert.True(retomada >= int.Parse(final!) + 5);
            if (interromper)
            {
                Assert.Empty(Process.GetProcessesByName("Foco.PonteFirefox"));
                Log("liberação sem ponte até o fim");
            }
            await ConferirLiberacao(navegador, alvo, tempo, fim, fim + TimeSpan.FromSeconds(15), "piloto");
            Assert.False((await _s.Status()).GetProperty("ativa").GetBoolean());
            await Video("depois");
            await Drive("depois");
            if (!interromper && !alternativas)
            {
                // Segunda sessão, agora sem os dois domínios incluídos na anterior.
                await _s.UsarListaDeProducao();
                var arquivo = Path.Combine(ConfigServico.Dev.PastaDados, "hora-agenda-dev.txt");
                var noite = new DateTimeOffset(new DateTime(2026, 12, 20, 22, 0, 0, DateTimeKind.Local));
                void Hora(int minutos)
                {
                    File.WriteAllText(arquivo + ".tmp", noite.AddMinutes(minutos).ToString("o"));
                    File.Move(arquivo + ".tmp", arquivo, true);
                }
                async Task Conferir(string fase)
                {
                    var aviso = new Uri(await ff.EmNovaAbaAsync("https://www.instagram.com/"));
                    Assert.Equal("moz-extension", aviso.Scheme);
                    Assert.Equal("/bloqueado.html", aviso.AbsolutePath);
                    var antes = int.Parse((await Js("String(window.quadros)"))!);
                    await Task.Delay(1200);
                    Assert.True(int.Parse((await Js("String(window.quadros)"))!) >= antes + 5);
                    Log($"{fase}: Instagram interceptado, vídeo permitido avançou");
                }
                try
                {
                    Hora(-1);
                    var agenda = await _s.Enviar(new { cmd = "salvar-agenda", horarios = new[] { new Horario([7], "22:00", "06:00", true) } });
                    Assert.True(agenda.GetProperty("ok").GetBoolean());
                    await _s.GarantirSessao();
                    await Task.Delay(2500);
                    await Conferir("segunda sessão manual");
                    Hora(0);
                    await Task.Delay(6000);
                    Assert.True((await _s.Status()).GetProperty("restanteSegundos").GetDouble() > 60);
                    await Conferir("sobreposição");
                    Assert.True(EsperarAte(() => _s.Status().GetAwaiter().GetResult().GetProperty("soAgenda").GetBoolean(),
                        TimeSpan.FromSeconds(75)));
                    await Conferir("só agenda");
                    await Adicionar("example.org");
                    await Task.Delay(2500);
                    Assert.Equal("moz-extension", new Uri(await ff.EmNovaAbaAsync(NovaUrl(alvo))).Scheme);
                    var relogio = Stopwatch.StartNew();
                    Hora(480);
                    await _s.EsperarSemBloqueioAsync(TimeSpan.FromSeconds(15));
                    await ConferirLiberacao(navegador, alvo, relogio, TimeSpan.Zero, TimeSpan.FromSeconds(15), "agenda");
                    await Drive("fim da agenda");
                    // Repetir a janela isoladamente para provar o início automático.
                    Hora(7 * 1440);
                    Assert.True(EsperarAte(() => _s.Status().GetAwaiter().GetResult().GetProperty("soAgenda").GetBoolean(),
                        TimeSpan.FromSeconds(15)));
                    await Task.Delay(3000);
                    Assert.Equal("moz-extension", new Uri(await ff.EmNovaAbaAsync(NovaUrl(alvo))).Scheme);
                    Log("nova agenda: alvo interceptado");
                }
                finally
                {
                    Hora(7 * 1440 + 480);
                    try
                    {
                        await _s.EsperarSemBloqueioAsync();
                        Assert.True((await _s.Enviar(new { cmd = "salvar-agenda", horarios = Array.Empty<Horario>() })).GetProperty("ok").GetBoolean());
                        Hora(8 * 1440 + 480);
                        Assert.Empty((await _s.Enviar(new { cmd = "ler-agenda" })).GetProperty("agenda").GetProperty("Horarios").EnumerateArray());
                    }
                    finally { File.Delete(arquivo); }
                }
            }
        }
        finally
        {
            await _s.EsperarSemBloqueioAsync();
            await ExcluirPerfisAsync(pasta);
        }
    }
}

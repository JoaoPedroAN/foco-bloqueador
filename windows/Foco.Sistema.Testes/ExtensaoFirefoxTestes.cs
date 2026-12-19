using System.Diagnostics;
using Foco.Servico;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

public partial class ServicoSistemaTestes
{
    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_ExtensaoFirefox() => VerificarExtensaoAsync(false);

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_QuedaFirefox() => VerificarExtensaoAsync(true);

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

    private async Task VerificarExtensaoAsync(bool interromper)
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
                await Js("""
                    (() => {
                      const v = document.createElement('video');
                      v.muted = v.loop = true;
                      v.src = 'https://mdn.github.io/shared-assets/videos/flower.webm?teste=' + crypto.randomUUID();
                      window.original = v.src;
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
            while (tempo.Elapsed < TimeSpan.FromSeconds(8) &&
                await Js("String(document.querySelector('video').hasAttribute('src'))") == "true")
                await Task.Delay(150);
            Log($"início até pausa: {inicio.ElapsedMilliseconds} ms");
            Assert.Equal("false", await Js("String(document.querySelector('video').hasAttribute('src'))"));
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
            Assert.Equal("true", await Js("String(document.querySelector('video').src === window.original)"));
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
        }
        finally
        {
            await _s.EsperarSemBloqueioAsync();
            await ExcluirPerfisAsync(pasta);
        }
    }
}

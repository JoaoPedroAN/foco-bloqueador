using System.Diagnostics;
using System.Text.Json;
using Foco.Nucleo;
using Foco.Servico;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

public partial class ServicoSistemaTestes
{
    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public async Task P3_ExtensaoFirefox()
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

            await Drive("antes");
            Assert.True((await navegador.Navegar(NovaUrl(alvo), default)).DocumentoValido);
            await Video("antes");
            await _s.GarantirSessao();
            string[] dominios = ["example.org", "mdn.github.io"];
            foreach (var valor in dominios)
                Assert.True((await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "Dominio", valor })).GetProperty("ok").GetBoolean());
            var lista = ListaBloqueio.DeJson((await _s.Enviar(new { cmd = "ler-lista" })).GetProperty("lista").GetRawText());
            foreach (var host in dominios)
                Assert.Contains(lista.ItensAtivos(), i => i.Tipo == TipoItem.Dominio && i.Valor == host);

            var piloto = pasta.CreateSubdirectory("piloto");
            foreach (var arquivo in new DirectoryInfo(Path.Combine(RaizDoRepositorio(), "windows", "ExtensaoFirefox")).GetFiles())
                arquivo.CopyTo(Path.Combine(piloto.FullName, arquivo.Name));
            var tempo = Stopwatch.StartNew();
            var restante = (await _s.Status()).GetProperty("restanteSegundos").GetDouble();
            Assert.InRange(restante, 25, 60);
            var fim = TimeSpan.FromSeconds(restante - 0.05);
            var restanteMs = (long)(fim - tempo.Elapsed).TotalMilliseconds;
            var fimUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + restanteMs;
            File.WriteAllText(Path.Combine(piloto.FullName, "sessao.js"),
                "var sessao = " + JsonSerializer.Serialize(new { dominios, restanteMs, fimUtc }) + ";");
            await ff.InstalarPilotoAsync(piloto.FullName);
            await Task.Delay(2000);
            var inicial = await Js("String(window.quadros)");
            Assert.Equal("true", await Js("String(document.querySelector('video').paused)"));
            await Js("document.querySelector('video').play().catch(() => {}); 'ok'");
            await Task.Delay(2000);
            var final = await Js("String(window.quadros)");
            Log($"pausa e tentativa de retomada: {inicial} → {final}");
            Assert.Equal(inicial, final);
            Assert.Equal("true", await Js("String(document.querySelector('video').paused)"));
            var tentativa = NovaUrl(alvo);
            var recebeuAlvo = false;
            await ff.ObservarRespostasAsync(r =>
            {
                if (r.GetProperty("url").GetString() == tentativa && r.GetProperty("status").GetInt32() == 200)
                    recebeuAlvo = true;
            });
            var destino = new Uri(await ff.EmNovaAbaAsync(tentativa));
            Log($"destino={destino.Scheme} aviso={destino.AbsolutePath == "/bloqueado.html"} alvoHTTP200={recebeuAlvo}");
            Assert.Equal("moz-extension", destino.Scheme);
            Assert.Equal("/bloqueado.html", destino.AbsolutePath);
            Assert.False(recebeuAlvo);
            await Drive("durante");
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

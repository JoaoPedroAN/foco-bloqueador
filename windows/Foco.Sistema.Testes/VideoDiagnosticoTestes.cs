using System.Text.Json;
using Foco.Servico;
using static Foco.Sistema.Testes.PoliticasSistemaTestes;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

public partial class ServicoSistemaTestes
{
    // Vídeo de exemplo da MDN. Sem conta, sem enviar mídia ao repositório.
    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public async Task W02_VideoNosQuatro()
    {
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        const string host = "mdn.github.io";
        const string video = "https://" + host + "/shared-assets/videos/flower.webm";
        var dir = Directory.CreateTempSubdirectory("foco-video-");
        var ff = Path.Combine(Assert.Single(AplicadorPoliticas.LocalizarDiretoriosFirefoxInstalados()), "firefox.exe");
        var br = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData }
            .Select(p => Path.Combine(Environment.GetFolderPath(p), @"BraveSoftware\Brave-Browser\Application\brave.exe"))
            .First(File.Exists);
        await _s.UsarListaDeProducao();
        await using var chrome = await CdpSessao.IniciarAsync(Chrome());
        await using var edge = await CdpSessao.IniciarAsync(Edge());
        await using var brave = await CdpSessao.IniciarAsync(br);
        await using var firefox = await FirefoxBidi.IniciarAsync(ff, dir.FullName);
        async Task<string?> Avaliar(CdpSessao c, string js) =>
            (await c.EnviarAsync("Runtime.evaluate", new { expression = js, returnByValue = true }))
                .GetProperty("result").GetProperty("result").GetProperty("value").GetString();
        Dictionary<string, Func<string, Task<string?>>> Leitores(CdpSessao c, CdpSessao e, CdpSessao b, FirefoxBidi f) =>
            new()
            {
                ["chrome"] = js => Avaliar(c, js), ["edge"] = js => Avaliar(e, js),
                ["brave"] = js => Avaliar(b, js), ["firefox"] = js => f.AvaliarTextoAsync(js, default)
            };
        var leitores = Leitores(chrome, edge, brave, firefox);
        var falhas = new List<string>();
        var pedidos = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();
        void Observar(JsonElement resposta)
        {
            if (!resposta.TryGetProperty("url", out var u) || u.GetString() is not { } url
                || !pedidos.TryGetValue(url, out var pedido)) return;
            string Campo(string nome) => resposta.TryGetProperty(nome, out var v) &&
                v.ValueKind is JsonValueKind.True or JsonValueKind.False or JsonValueKind.Number ? v.ToString() : "?";
            lock (falhas)
                File.AppendAllText(Path.Combine(PastaEvidencias!, "rede-video.log"),
                    $"{pedido} http={Campo("status")} cache={Campo("fromCache")} disco={Campo("fromDiskCache")} " +
                    $"reutilizada={Campo("connectionReused")} conexao={Campo("connectionId")}\n");
        }
        chrome.MedirResposta = edge.MedirResposta = brave.MedirResposta = Observar;
        await firefox.ObservarRespostasAsync(Observar);
        async Task Medir(string fase, bool novo, bool deveTocar, Dictionary<string, Func<string, Task<string?>>>? outros = null)
        {
            var provas = await Task.WhenAll((outros ?? leitores).Select(async item =>
            {
                var ler = item.Value;
                if (novo)
                {
                    var url = $"{video}?teste={Guid.NewGuid():N}";
                    pedidos[url] = $"{fase} {item.Key}";
                    await ler($$"""
                        (() => {
                          const v = document.createElement('video');
                          document.body.replaceChildren(v);
                          v.muted = true; v.loop = true; v.src = '{{url}}';
                          window.quadros = 0;
                          function contar() {
                            if (v.isConnected) { window.quadros++; v.requestVideoFrameCallback(contar); }
                          }
                          v.requestVideoFrameCallback(contar);
                          v.play().catch(() => {});
                          return 'iniciado';
                        })()
                        """);
                }
                await Task.Delay(3500);
                var antes = int.Parse((await ler("String(window.quadros)"))!);
                await Task.Delay(2000);
                var depois = int.Parse((await ler("String(window.quadros)"))!);
                var erro = await ler("String(document.querySelector('video').error?.code ?? 0)");
                var avancou = depois - antes;
                var ok = deveTocar ? avancou >= 5 && erro == "0" : novo
                    ? depois == 0 && erro is "2" or "4" : avancou == 0;
                return (ok, linha: $"{fase} {item.Key} inicial={antes} final={depois} erro={erro} ok={ok}");
            }));
            lock (falhas)
            {
                File.AppendAllLines(Path.Combine(PastaEvidencias!, "video.log"), provas.Select(p => p.linha));
                falhas.AddRange(provas.Where(p => !p.ok).Select(p => p.linha));
            }
        }

        await Medir("antes", true, true);
        await _s.GarantirSessao();
        Assert.True(EsperarAte(() => EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(12)));
        await Medir("permitido", true, true);
        var r = await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "Dominio", valor = host });
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.True(EsperarAte(() => EstaBloqueado(host), TimeSpan.FromSeconds(10)));
        await Medir("ja-carregado", false, false);
        // Mesma máquina e mesmo instante, mas sem qualquer conexão anterior com a origem.
        await using var novoChrome = await CdpSessao.IniciarAsync(Chrome());
        await using var novoEdge = await CdpSessao.IniciarAsync(Edge());
        await using var novoBrave = await CdpSessao.IniciarAsync(br);
        await using var novoFirefox = await FirefoxBidi.IniciarAsync(ff, dir.FullName);
        novoChrome.MedirResposta = novoEdge.MedirResposta = novoBrave.MedirResposta = Observar;
        await novoFirefox.ObservarRespostasAsync(Observar);
        var novos = Leitores(novoChrome, novoEdge, novoBrave, novoFirefox);
        Assert.True(EstaBloqueado(host));
        await Task.WhenAll(Medir("nova-carga", true, false), Medir("perfil-novo", true, false, novos));
        Assert.True((await _s.Status()).GetProperty("ativa").GetBoolean());
        await _s.EsperarSemBloqueioAsync();
        Assert.True(EsperarAte(() => HashHosts() == _s.HashOriginal && !EstaBloqueado(host), TimeSpan.FromSeconds(15)));
        await Task.WhenAll(Medir("depois", true, true), Medir("depois-novo", true, true, novos));
        Assert.True(falhas.Count == 0, string.Join(Environment.NewLine, falhas));
    }
}

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Foco.Nucleo;
using Foco.Servico;
using Microsoft.Win32;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

/// <summary>
/// W04 no runner descartável: valida políticas oficiais no Chrome real (URLBlocklist + DnsOverHttpsMode),
/// distinção explícita de falha DNS/hosts (ERR_BLOCKED_BY_ADMINISTRATOR vs ERR_ADDRESS_INVALID),
/// comportamento de abas abertas, restauração exata com proteção de políticas prévias e verificação W02 (Drive).
/// NUNCA roda no notebook ([FatoSistema]).
/// </summary>
[Collection("Sistema")]
public class PoliticasSistemaTestes
{
    private static string LocalizarChromium(string aplicativo, string navegador)
    {
        return new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }
            .Select(pasta => Path.Combine(Environment.GetFolderPath(pasta), aplicativo))
            .FirstOrDefault(File.Exists) ?? throw new FileNotFoundException($"{navegador} não encontrado no runner.");
    }

    internal static string Chrome() => LocalizarChromium(@"Google\Chrome\Application\chrome.exe", "Chrome");
    internal static string Edge() => LocalizarChromium(@"Microsoft\Edge\Application\msedge.exe", "Edge");

    private static int PortaLivre()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }

    internal sealed class CdpSessao : IAsyncDisposable
    {
        private readonly Process _proc;
        private readonly ClientWebSocket _ws = new();
        private readonly string _perfil;
        private int _seq;
        private string? _abaPrincipal;
        internal Action<JsonElement>? MedirResposta { get; set; }
        public List<string> FalhasRede { get; } = [];
        public HashSet<string> DocumentosHttpOk { get; } = [];
        public Dictionary<string, int> DocumentosHttpStatus { get; } = [];
        public Dictionary<string, string> DocumentosFalhas { get; } = [];
        private readonly Dictionary<string, string> _requisicoesDocumento = [];

        private CdpSessao(Process proc, string perfil) => (_proc, _perfil) = (proc, perfil);

        public static async Task<CdpSessao> IniciarAsync(string exe, bool piloto = false, bool aplicativoWeb = false)
        {
            var porta = PortaLivre();
            var perfil = Path.Combine(Path.GetTempPath(), "foco-cdp-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(perfil);

            var args = $"--headless=new --disable-gpu --no-sandbox --remote-debugging-port={porta} --remote-allow-origins=* --user-data-dir=\"{perfil}\" --window-size=1280,800 about:blank";
            if (piloto)
            {
                Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
                var pasta = Path.Combine(ProvasDoRunner.RaizDoRepositorio(), "extensao-chromium");
                args = $"--headless=new --no-first-run --no-default-browser-check --remote-debugging-port={porta} --user-data-dir=\"{perfil}\" --load-extension=\"{pasta}\" about:blank";
                // Chrome for Testing só expõe PWA.install ao ensaio com a opção explícita.
                if (aplicativoWeb) args = "--enable-devtools-pwa-handler " + args;
            }
            var proc = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true })!;
            var s = new CdpSessao(proc, perfil);

            using var http = new HttpClient();
            string? wsUrl = null;
            string? alvo = null;
            for (var i = 0; i < 40; i++)
            {
                try
                {
                    var json = await http.GetStringAsync($"http://127.0.0.1:{porta}/json/list");
                    var arr = JsonNode.Parse(json)?.AsArray();
                    var page = arr?.FirstOrDefault(n => n?["type"]?.GetValue<string>() == "page");
                    wsUrl = page?["webSocketDebuggerUrl"]?.GetValue<string>();
                    alvo = page?["id"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(wsUrl)) break;
                }
                catch { }
                await Task.Delay(250);
            }
            if (string.IsNullOrEmpty(wsUrl))
            {
                await s.DisposeAsync();
                throw new InvalidOperationException("Não foi possível conectar ao CDP do Chrome.");
            }

            if (aplicativoWeb)
            {
                Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
                var versao = await http.GetStringAsync($"http://127.0.0.1:{porta}/json/version");
                wsUrl = JsonNode.Parse(versao)!["webSocketDebuggerUrl"]!.GetValue<string>();
            }
            await s._ws.ConnectAsync(new Uri(wsUrl), CancellationToken.None);
            if (aplicativoWeb)
                s._abaPrincipal = (await s.EnviarAsync("Target.attachToTarget", new { targetId = alvo, flatten = true }))
                    .GetProperty("result").GetProperty("sessionId").GetString();
            await s.EnviarAsync("Page.enable");
            await s.EnviarAsync("Network.enable");
            await s.EnviarAsync("Runtime.enable");
            return s;
        }

        public async Task<JsonElement> EnviarAsync(string metodo, object? parametros = null, int timeoutMs = 20_000)
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            return await EnviarAsync(metodo, parametros, cts.Token);
        }

        public async Task<JsonElement> EnviarAsync(string metodo, object? parametros, CancellationToken ct, string? sessionId = null)
        {
            var id = Interlocked.Increment(ref _seq);
            if (!metodo.StartsWith("PWA.") && !metodo.StartsWith("Target.")) sessionId ??= _abaPrincipal;
            var payload = sessionId == null
                ? JsonSerializer.Serialize(new { id, method = metodo, @params = parametros ?? new { } })
                : JsonSerializer.Serialize(new { id, method = metodo, @params = parametros, sessionId });
            await _ws.SendAsync(Encoding.UTF8.GetBytes(payload), WebSocketMessageType.Text, true, ct);

            var buffer = new byte[64 * 1024];
            while (!ct.IsCancellationRequested)
            {
                using var ms = new MemoryStream();
                WebSocketReceiveResult r;
                do
                {
                    r = await _ws.ReceiveAsync(buffer, ct);
                    if (r.MessageType == WebSocketMessageType.Close) throw new IOException("CDP fechou");
                    ms.Write(buffer, 0, r.Count);
                } while (!r.EndOfMessage);

                var doc = JsonDocument.Parse(ms.ToArray()).RootElement.Clone();
                if (doc.TryGetProperty("method", out var mProp))
                {
                    var m = mProp.GetString();
                    if (m == "Network.requestWillBeSent" && doc.TryGetProperty("params", out var reqParams)
                        && reqParams.TryGetProperty("type", out var reqTipo) && reqTipo.GetString() == "Document"
                        && reqParams.TryGetProperty("requestId", out var reqIdProp)
                        && reqParams.TryGetProperty("request", out var reqObj)
                        && reqObj.TryGetProperty("url", out var reqUrlProp)
                        && reqIdProp.GetString() is { } rId && reqUrlProp.GetString() is { } rUrl)
                    {
                        _requisicoesDocumento[rId] = rUrl;
                    }
                    if (m == "Network.loadingFailed" && doc.TryGetProperty("params", out var p) && p.TryGetProperty("errorText", out var err))
                    {
                        var textoErro = err.GetString() ?? "";
                        FalhasRede.Add(textoErro);
                        if (p.TryGetProperty("type", out var fTipo) && fTipo.GetString() == "Document"
                            && p.TryGetProperty("requestId", out var fIdProp)
                            && fIdProp.GetString() is { } fId
                            && _requisicoesDocumento.TryGetValue(fId, out var fUrl))
                        {
                            DocumentosFalhas[fUrl] = textoErro;
                        }
                    }
                    if (m == "Network.responseReceived" && MedirResposta != null)
                        MedirResposta(doc.GetProperty("params").GetProperty("response"));
                    if (m == "Network.responseReceived" && doc.TryGetProperty("params", out var resposta)
                        && resposta.GetProperty("type").GetString() == "Document")
                    {
                        var http = resposta.GetProperty("response");
                        if (http.GetProperty("url").GetString() is { } url)
                        {
                            var status = (int)http.GetProperty("status").GetDouble();
                            DocumentosHttpStatus[url] = status;
                            if (status is >= 200 and < 300)
                                DocumentosHttpOk.Add(url);
                        }
                    }
                    continue;
                }
                if (doc.TryGetProperty("id", out var idProp) && idProp.GetInt32() == id)
                    return doc;
            }
            throw new TimeoutException($"Timeout CDP em {metodo}");
        }

        public async Task<(string Url, string Title, string Texto)> LerPaginaAsync(CancellationToken ct = default)
        {
            using var limite = ct.CanBeCanceled ? null : new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var r = await EnviarAsync("Runtime.evaluate", new
            {
                expression = "JSON.stringify({ url: location.href, title: document.title, text: document.body ? document.body.innerText : '' })",
                returnByValue = true
            }, limite?.Token ?? ct);
            if (!r.TryGetProperty("result", out var res) || !res.TryGetProperty("result", out var inner) || !inner.TryGetProperty("value", out var val))
                return ("", "", "");
            var obj = JsonDocument.Parse(val.GetString() ?? "{}").RootElement;
            return (
                obj.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "",
                obj.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "",
                obj.TryGetProperty("text", out var x) ? x.GetString() ?? "" : ""
            );
        }

        public async Task NavegarAsync(string url, int esperaMs = 2500)
        {
            FalhasRede.Clear();
            DocumentosHttpOk.Clear();
            DocumentosHttpStatus.Clear();
            DocumentosFalhas.Clear();
            var resposta = await EnviarAsync("Page.navigate", new { url });
            if (resposta.TryGetProperty("result", out var resultado) && resultado.TryGetProperty("errorText", out var erro))
                FalhasRede.Add(erro.GetString() ?? "");
            await Task.Delay(esperaMs);
            await LerPaginaAsync(); // drena eventos Network.loadingFailed pendentes no socket
        }

        public async Task RecarregarAsync(int esperaMs = 2500)
        {
            FalhasRede.Clear();
            DocumentosHttpOk.Clear();
            DocumentosHttpStatus.Clear();
            DocumentosFalhas.Clear();
            await EnviarAsync("Page.reload", new { ignoreCache = true });
            await Task.Delay(esperaMs);
            await LerPaginaAsync();
        }

        public async Task SalvarScreenshotAsync(string nomePng)
        {
            if (PastaEvidencias is null) return;
            Directory.CreateDirectory(PastaEvidencias);
            var r = await EnviarAsync("Page.captureScreenshot", new { format = "png" });
            if (r.TryGetProperty("result", out var res) && res.TryGetProperty("data", out var b64))
                await File.WriteAllBytesAsync(Path.Combine(PastaEvidencias, nomePng), Convert.FromBase64String(b64.GetString()!));
        }

        public async ValueTask DisposeAsync()
        {
            try { _ws.Dispose(); } catch { }
            try { if (!_proc.HasExited) _proc.Kill(true); } catch { }
            _proc.Dispose();
            await Task.Delay(300);
            try { if (Directory.Exists(_perfil)) Directory.Delete(_perfil, true); } catch { }
        }
    }

    [FatoSistema, Trait("Categoria", "PoliticasExperimental")]
    public Task Politicas_Chrome_URLBlocklist_BloqueiaComErroDePolitica_EAbasAbertas() =>
        VerificarChromiumAsync(Chrome(), "chrome", "03-chrome-bloqueado-politica.png", "politicas-3-depois-reverter.png");

    [FatoSistema, Trait("Categoria", "PoliticasExperimental")]
    public Task Politicas_Edge_URLBlocklist_BloqueiaELiberaNaMesmaInstancia() =>
        VerificarChromiumAsync(Edge(), "edge", "politicas-edge-bloqueado.png", "politicas-edge-liberado.png");

    private static async Task VerificarChromiumAsync(string exe, string navegador, string capturaBloqueio, string capturaReversao)
    {
        const string url = "https://example.com/";
        var pasta = Directory.CreateTempSubdirectory("foco-w04-sis-");
        var diagnostico = new List<string> { $"Executável: {Path.GetFileName(exe)}" };
        var aplicador = new AplicadorPoliticas(
            Path.Combine(pasta.FullName, "manifesto.json"),
            new RegistroWindowsPoliticas(),
            () => [],
            diagnostico.Add);

        Assert.False(EstaBloqueado("example.com"));
        await using var cdp = await CdpSessao.IniciarAsync(exe);
        try
        {
            await cdp.EnviarAsync("Network.setCacheDisabled", new { cacheDisabled = true });
            await cdp.NavegarAsync(url, 3000);
            var antes = await cdp.LerPaginaAsync();
            Assert.Equal(url, antes.Url);
            Assert.Contains(url, cdp.DocumentosHttpOk);
            await cdp.SalvarScreenshotAsync($"politicas-{navegador}-aba-antes.png");

            Assert.Equal(0, aplicador.Aplicar(["example.com", "instagram.com", "youtube.com"]).Erros);
            var parada = await cdp.LerPaginaAsync();
            diagnostico.Add($"Aba ociosa permaneceu renderizada: {parada.Url == url && parada.Texto == antes.Texto}");

            var bloqueou = false;
            for (var tentativa = 0; tentativa < 10 && !bloqueou; tentativa++)
            {
                if (tentativa == 0)
                    await cdp.RecarregarAsync(1000);
                else
                    await cdp.NavegarAsync(url, 1000);
                bloqueou = cdp.FalhasRede.Any(f => f.Contains("ERR_BLOCKED_BY_ADMINISTRATOR", StringComparison.Ordinal));
                diagnostico.Add($"Navegação na aba aberta ({tentativa + 1}): [{string.Join(", ", cdp.FalhasRede)}]");
            }
            Assert.True(bloqueou, $"{navegador}: a próxima navegação após a recarga de políticas deve bloquear na mesma aba.");
            Assert.DoesNotContain("ERR_ADDRESS_INVALID", string.Join(" ", cdp.FalhasRede));
            await cdp.SalvarScreenshotAsync(capturaBloqueio);

            var swVolta = Stopwatch.StartNew();
            Assert.Equal(0, aplicador.Reverter().Erros);
            Assert.False(aplicador.TemManifesto);
            var voltouDinamico = await EsperarAcessoChromiumAsync(cdp, url, swVolta, "Reversão", diagnostico);
            diagnostico.Add($"voltouDinamico: {voltouDinamico} ({swVolta.Elapsed.TotalSeconds:F1}s)");
            if (voltouDinamico)
                await cdp.SalvarScreenshotAsync(capturaReversao);
            else
                await DiagnosticarAtualizacaoListaAsync(aplicador, cdp, url, diagnostico);

            await using var cdpNovo = await CdpSessao.IniciarAsync(exe);
            await cdpNovo.NavegarAsync(url);
            var voltouNovaInstancia = cdpNovo.DocumentosHttpOk.Contains(url) && (await cdpNovo.LerPaginaAsync()).Url == url;
            diagnostico.Add($"voltouNovaInstancia: {voltouNovaInstancia}");
            Assert.True(voltouDinamico, $"{navegador}: URL deve ser liberada na instância já aberta em até 15 s.");
            Assert.True(voltouNovaInstancia);
        }
        finally
        {
            aplicador.Reverter();
            if (PastaEvidencias is { } evidencias)
            {
                Directory.CreateDirectory(evidencias);
                File.WriteAllLines(Path.Combine(evidencias, $"politicas-{navegador}-resumo.log"), diagnostico);
            }
            pasta.Delete(recursive: true);
        }
    }

    private static async Task<bool> EsperarAcessoChromiumAsync(
        CdpSessao cdp, string url, Stopwatch cronometro, string etapa, List<string> diagnostico)
    {
        while (cronometro.ElapsedMilliseconds < 14_000)
        {
            await cdp.NavegarAsync(url, 700);
            var pagina = await cdp.LerPaginaAsync();
            var httpOk = cdp.DocumentosHttpOk.Contains(url);
            diagnostico.Add($"{etapa} ({cronometro.Elapsed.TotalSeconds:F1}s): HTTP 2xx={httpOk}; falhas=[{string.Join(", ", cdp.FalhasRede)}]");
            if (cronometro.ElapsedMilliseconds <= 15_000 && pagina.Url == url && httpOk)
                return true;
        }

        return false;
    }

    private static async Task DiagnosticarAtualizacaoListaAsync(
        AplicadorPoliticas aplicador, CdpSessao cdp, string url, List<string> diagnostico)
    {
        // Somente no runner e após a falha da asserção principal. Mantém a aba de teste e a
        // chave URLBlocklist, primeiro trocando as regras, depois deixando a lista vazia.
        try
        {
            (string Etapa, string[] Regras)[] cenarios =
            [
                ("Substituição por domínio reservado", ["foco-teste.invalid"]),
                ("Limpeza de valores mantendo a subchave", [])
            ];
            foreach (var (etapa, regras) in cenarios)
            {
                var reaplicar = aplicador.Aplicar(["example.com"]);
                var bloqueou = false;
                for (var i = 0; i < 10 && !bloqueou; i++)
                {
                    await cdp.NavegarAsync(url, 1000);
                    bloqueou = cdp.FalhasRede.Any(f => f.Contains("ERR_BLOCKED_BY_ADMINISTRATOR", StringComparison.Ordinal));
                }

                diagnostico.Add($"{etapa}: bloqueio antes da mudança={bloqueou}; erros da reaplicação={reaplicar.Erros}.");
                var cronometro = Stopwatch.StartNew();
                var mudanca = aplicador.Aplicar(regras);
                diagnostico.Add($"{etapa}: erros da mudança={mudanca.Erros}.");
                var acesso = await EsperarAcessoChromiumAsync(cdp, url, cronometro, etapa, diagnostico);
                diagnostico.Add($"{etapa}: acesso em até 15 s={acesso}; controle de bloqueio válido={bloqueou}.");
            }
        }
        finally
        {
            var reversao = aplicador.Reverter();
            diagnostico.Add($"Diagnóstico: reversão final, erros={reversao.Erros}.");
        }
    }

    [FatoSistema, Trait("Categoria", "PoliticasExperimental"), Trait("Objetivo", "Caracterizacao")]
    public async Task Politicas_Firefox_LePoliciesJsonRealNoInicioEBloqueiaAteReiniciar()
    {
        var dirFirefox = Assert.Single(AplicadorPoliticas.LocalizarDiretoriosFirefoxInstalados());
        var exe = Path.Combine(dirFirefox, "firefox.exe");
        var policies = Path.Combine(dirFirefox, "distribution", "policies.json");
        var registro = new RegistroWindowsPoliticas();
        Assert.False(registro.ChaveExiste(MontadorPoliticas.CaminhoRegistroFirefox),
            "Este teste isola o policies.json como fonte das políticas Firefox.");
        Assert.False(File.Exists(policies), "O runner deve começar sem policies.json.");
        var pasta = Directory.CreateTempSubdirectory("foco-w04-firefox-");
        var diagnostico = new List<string> { $"Executável: {Path.GetFileName(exe)}" };
        var aplicador = new AplicadorPoliticas(Path.Combine(pasta.FullName, "manifesto.json"),
            registro, () => [dirFirefox], diagnostico.Add);
        try
        {
            Assert.Equal(0, aplicador.Aplicar(["example.com"]).Erros);
            diagnostico.Add(File.ReadAllText(policies));
            Assert.False(registro.ChaveExiste(MontadorPoliticas.CaminhoRegistroFirefox));

            await using (var firefox = await FirefoxBidi.IniciarAsync(exe, pasta.FullName))
            {
                await ConferirFirefoxAsync(firefox, "com-politica", bloqueado: true, diagnostico);
                Assert.Equal(0, aplicador.Reverter().Erros);
                Assert.False(aplicador.TemManifesto);
                Assert.False(File.Exists(policies));
                await ConferirFirefoxAsync(firefox, "apos-reverter-mesma-instancia", bloqueado: true, diagnostico);
            }

            await using var firefoxNovo = await FirefoxBidi.IniciarAsync(exe, pasta.FullName);
            await ConferirFirefoxAsync(firefoxNovo, "apos-reverter-nova-instancia", bloqueado: false, diagnostico);
        }
        finally
        {
            aplicador.Reverter();
            if (PastaEvidencias is { } evidencias)
            {
                Directory.CreateDirectory(evidencias);
                File.WriteAllLines(Path.Combine(evidencias, "politicas-firefox-resumo.log"), diagnostico);
            }
            pasta.Delete(recursive: true);
        }
    }

    private static async Task ConferirFirefoxAsync(FirefoxBidi firefox, string etapa, bool bloqueado, List<string> diagnostico)
    {
        var url = $"https://example.com/?etapa={etapa}";
        var resposta = await firefox.NavegarAsync(url);
        diagnostico.Add($"{etapa}: {resposta}");
        if (bloqueado)
        {
            Assert.Equal("error", resposta.GetProperty("type").GetString());
            Assert.Contains("NS_ERROR_BLOCKED_BY_POLICY", resposta.GetProperty("message").GetString());
        }
        else
        {
            Assert.Equal("success", resposta.GetProperty("type").GetString());
            Assert.Equal(url, resposta.GetProperty("result").GetProperty("url").GetString());
            Assert.False(string.IsNullOrWhiteSpace(await firefox.LerTextoAsync()));
            diagnostico.Add($"{etapa}: documento carregado em {url}");
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public void Politicas_Preexistentes_PreservaERestauraTiposEValoresExatos_EVerificaNavegadoresNoRunner()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "foco-w04-reg-" + Guid.NewGuid().ToString("N"));
        var dirFfTemp = Path.Combine(pasta, "firefox-temp");
        Directory.CreateDirectory(dirFfTemp);
        var manifestPath = Path.Combine(pasta, "manifesto.json");

        var reg = new RegistroWindowsPoliticas(permitirSistemaReal: false);
        var aplicador = new AplicadorPoliticas(manifestPath, reg, () => [dirFfTemp]);

        // Diagnóstico somente leitura dos navegadores instalados no runner
        var caminhos = new[]
        {
            ("Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe"),
            ("Edge", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"),
            ("Brave", @"C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe"),
            ("Firefox", @"C:\Program Files\Mozilla Firefox\firefox.exe"),
        };
        var instalados = string.Join("; ", caminhos.Select(c => $"{c.Item1}={(File.Exists(c.Item2) ? "SIM" : "NAO")}"));
        Registrar("politicas-navegadores-runner.png", $"'Navegadores no runner: {instalados}'");

        // Snapshot pré-teste no runner para garantir limpeza absoluta no finally
        var chromeExistia = reg.ChaveExiste(@"SOFTWARE\Policies\Google\Chrome");
        var edgeExistia = reg.ChaveExiste(@"SOFTWARE\Policies\Microsoft\Edge");
        var chromeValsAntes = reg.LerValores(@"SOFTWARE\Policies\Google\Chrome");
        var edgeValsAntes = reg.LerValores(@"SOFTWARE\Policies\Microsoft\Edge");

        try
        {
            // Semeia políticas prévias de tipos distintos
            reg.GarantirChave(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist");
            reg.DefinirValor(@"SOFTWARE\Policies\Google\Chrome", "DnsOverHttpsMode", new(TipoValorRegistro.String, "automatic"));
            reg.DefinirValor(@"SOFTWARE\Policies\Google\Chrome", "RestoreOnStartup", new(TipoValorRegistro.DWord, 4));
            reg.DefinirValor(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist", "1", new(TipoValorRegistro.String, "preexistente.example"));

            reg.GarantirChave(@"SOFTWARE\Policies\Microsoft\Edge");
            reg.DefinirValor(@"SOFTWARE\Policies\Microsoft\Edge", "DnsOverHttpsMode", new(TipoValorRegistro.DWord, 1));

            // Aplica Foco
            var res = aplicador.Aplicar(["instagram.com", "youtube.com"]);
            Assert.Equal(0, res.Erros);
            Assert.Equal("off", reg.LerValores(@"SOFTWARE\Policies\Google\Chrome")["DnsOverHttpsMode"].Valor);
            Assert.Equal("off", reg.LerValores(@"SOFTWARE\Policies\Microsoft\Edge")["DnsOverHttpsMode"].Valor);
            Assert.Equal("off", reg.LerValores(@"SOFTWARE\Policies\BraveSoftware\Brave")["DnsOverHttpsMode"].Valor);

            var chromeBl = reg.LerValores(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist");
            Assert.Equal("preexistente.example", chromeBl["1"].Valor);
            Assert.Contains(chromeBl.Values, v => Equals(v.Valor, "instagram.com"));

            // Simula entrada externa de terceiro durante a sessão
            reg.DefinirValor(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist", "99", new(TipoValorRegistro.String, "terceiro-externo.example"));

            // Reverte Foco
            var rev = aplicador.Reverter();
            Assert.Equal(0, rev.Erros);
            Assert.False(File.Exists(manifestPath));

            // Confere restauração exata de tipos e preservação de pré-existentes + externos
            var chromePos = reg.LerValores(@"SOFTWARE\Policies\Google\Chrome");
            Assert.Equal(TipoValorRegistro.String, chromePos["DnsOverHttpsMode"].Tipo);
            Assert.Equal("automatic", chromePos["DnsOverHttpsMode"].Valor);
            Assert.Equal(TipoValorRegistro.DWord, chromePos["RestoreOnStartup"].Tipo);
            Assert.Equal(4, chromePos["RestoreOnStartup"].Valor);

            var chromeBlPos = reg.LerValores(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist");
            Assert.Equal("preexistente.example", chromeBlPos["1"].Valor);
            Assert.Equal("terceiro-externo.example", chromeBlPos["99"].Valor);
            Assert.DoesNotContain(chromeBlPos.Values, v => Equals(v.Valor, "instagram.com"));

            var edgePos = reg.LerValores(@"SOFTWARE\Policies\Microsoft\Edge");
            Assert.Equal(TipoValorRegistro.DWord, edgePos["DnsOverHttpsMode"].Tipo);
            Assert.Equal(1, edgePos["DnsOverHttpsMode"].Valor);

            // Brave não tinha chaves antes -> nenhuma chave residual
            Assert.False(reg.ChaveExiste(@"SOFTWARE\Policies\BraveSoftware\Brave"));
            Assert.False(reg.ChaveExiste(@"SOFTWARE\Policies\BraveSoftware"));
        }
        finally
        {
            aplicador.Reverter();
            // Limpa somente os valores semeados pelo teste
            if (!chromeExistia)
            {
                reg.RemoverValor(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist", "1");
                reg.RemoverValor(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist", "99");
                reg.TentarRemoverChaveSeVazia(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist");
                reg.RemoverValor(@"SOFTWARE\Policies\Google\Chrome", "DnsOverHttpsMode");
                reg.RemoverValor(@"SOFTWARE\Policies\Google\Chrome", "RestoreOnStartup");
                reg.TentarRemoverChaveSeVazia(@"SOFTWARE\Policies\Google\Chrome");
                reg.TentarRemoverChaveSeVazia(@"SOFTWARE\Policies\Google");
            }
            else
            {
                reg.RemoverValor(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist", "1");
                reg.RemoverValor(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist", "99");
                reg.TentarRemoverChaveSeVazia(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist");
                if (chromeValsAntes.TryGetValue("DnsOverHttpsMode", out var origDoH)) reg.DefinirValor(@"SOFTWARE\Policies\Google\Chrome", "DnsOverHttpsMode", origDoH);
                else reg.RemoverValor(@"SOFTWARE\Policies\Google\Chrome", "DnsOverHttpsMode");
                if (chromeValsAntes.TryGetValue("RestoreOnStartup", out var origRos)) reg.DefinirValor(@"SOFTWARE\Policies\Google\Chrome", "RestoreOnStartup", origRos);
                else reg.RemoverValor(@"SOFTWARE\Policies\Google\Chrome", "RestoreOnStartup");
            }
            if (!edgeExistia)
            {
                reg.RemoverValor(@"SOFTWARE\Policies\Microsoft\Edge", "DnsOverHttpsMode");
                reg.TentarRemoverChaveSeVazia(@"SOFTWARE\Policies\Microsoft\Edge");
                reg.TentarRemoverChaveSeVazia(@"SOFTWARE\Policies\Microsoft");
            }
            else
            {
                if (edgeValsAntes.TryGetValue("DnsOverHttpsMode", out var origEdgeDoH)) reg.DefinirValor(@"SOFTWARE\Policies\Microsoft\Edge", "DnsOverHttpsMode", origEdgeDoH);
                else reg.RemoverValor(@"SOFTWARE\Policies\Microsoft\Edge", "DnsOverHttpsMode");
            }
            try { Directory.Delete(pasta, true); } catch { }
        }
    }

    [FatoSistema, Trait("Categoria", "PoliticasExperimental")]
    public async Task Politicas_Drive_PendenciaW02_VerificaAcessoDriveComBloqueio()
    {
        var chrome = Chrome();
        var pasta = Path.Combine(Path.GetTempPath(), "foco-w04-w02-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        var aplicador = new AplicadorPoliticas(
            Path.Combine(pasta, "manifesto.json"),
            new RegistroWindowsPoliticas(permitirSistemaReal: false),
            AplicadorPoliticas.LocalizarDiretoriosFirefoxInstalados);

        await using var cdp = await CdpSessao.IniciarAsync(chrome);
        try
        {
            // Controle antes: drive.google.com acessível
            await cdp.NavegarAsync("https://drive.google.com", 3000);
            var driveAntes = await cdp.LerPaginaAsync();
            var driveAntesAcessivel = !cdp.FalhasRede.Any(f => f.Contains("ERR_BLOCKED_BY_ADMINISTRATOR", StringComparison.OrdinalIgnoreCase));
            Assert.True(driveAntesAcessivel);

            // Aplica lista padrão real de domínios (inclui googlevideo.com, youtube.com, ytimg.com)
            var dominiosProd = ListaPadrao.Carregar(dev: false).ItensAtivos()
                .Where(i => i.Tipo == TipoItem.Dominio).Select(i => i.Valor).ToArray();
            var res = aplicador.Aplicar(dominiosProd);
            Assert.Equal(0, res.Erros);
            await Task.Delay(2500);

            // youtube.com e subdomínio aleatório de googlevideo.com ficam bloqueados por URLBlocklist (aguarda WatchRegistry)
            var ytBloqueado = false;
            for (var i = 0; i < 8; i++)
            {
                await cdp.NavegarAsync("https://www.youtube.com", 2000);
                if (cdp.FalhasRede.Any(f => f.Contains("ERR_BLOCKED_BY_ADMINISTRATOR", StringComparison.OrdinalIgnoreCase)))
                {
                    ytBloqueado = true;
                    break;
                }
            }

            // drive.google.com permanece liberado (não bloqueado pela política)
            await cdp.NavegarAsync("https://drive.google.com", 2500);
            var driveComBloqueio = !cdp.FalhasRede.Any(f => f.Contains("ERR_BLOCKED_BY_ADMINISTRATOR", StringComparison.OrdinalIgnoreCase));
            Assert.True(driveComBloqueio, "drive.google.com nunca pode ser bloqueado");

            await cdp.NavegarAsync("https://r1---sn-test.googlevideo.com/videoplayback", 2000);
            var gvBloqueado = cdp.FalhasRede.Any(f => f.Contains("ERR_BLOCKED_BY_ADMINISTRATOR", StringComparison.OrdinalIgnoreCase));

            Assert.True(ytBloqueado, "youtube.com deve ficar bloqueado por URLBlocklist");
            Assert.True(gvBloqueado, "subdomínio de googlevideo.com deve ficar bloqueado por URLBlocklist");

            Registrar("politicas-w02-drive-diagnostico.png",
                $"'drive.google.com antes: ok={driveAntesAcessivel} (url={driveAntes.Url})'; 'drive.google.com com lista ativa: ok={driveComBloqueio}'; 'youtube.com bloqueado: {ytBloqueado}'; 'r1---sn-test.googlevideo.com bloqueado: {gvBloqueado}'; 'limitacao de prova: nenhum video publico de aula sem login/dados pessoais disponivel no runner para medir reproducao real; pendencia W02 mantida para W09/W11 sem alterar lista padrao.'");
        }
        finally
        {
            aplicador.Reverter();
            try { Directory.Delete(pasta, true); } catch { }
        }
    }
}

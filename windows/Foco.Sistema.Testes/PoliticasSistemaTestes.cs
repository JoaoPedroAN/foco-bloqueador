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
    private static string LocalizarChromeOuEdge() =>
        new[]
        {
            @"C:\Program Files\Google\Chrome\Application\chrome.exe",
            @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
            @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
            @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
        }.FirstOrDefault(File.Exists) ?? throw new FileNotFoundException("Chrome/Edge não encontrado no runner.");

    private static int PortaLivre()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return ((IPEndPoint)l.LocalEndpoint).Port;
    }

    private sealed class CdpSessao : IAsyncDisposable
    {
        private readonly Process _proc;
        private readonly ClientWebSocket _ws = new();
        private readonly string _perfil;
        private int _seq;
        public List<string> FalhasRede { get; } = [];

        private CdpSessao(Process proc, string perfil) => (_proc, _perfil) = (proc, perfil);

        public static async Task<CdpSessao> IniciarAsync(string exe)
        {
            var porta = PortaLivre();
            var perfil = Path.Combine(Path.GetTempPath(), "foco-cdp-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(perfil);

            var args = $"--headless=new --disable-gpu --no-sandbox --remote-debugging-port={porta} --remote-allow-origins=* --user-data-dir=\"{perfil}\" --window-size=1280,800 about:blank";
            var proc = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true })!;
            var s = new CdpSessao(proc, perfil);

            using var http = new HttpClient();
            string? wsUrl = null;
            for (var i = 0; i < 40; i++)
            {
                try
                {
                    var json = await http.GetStringAsync($"http://127.0.0.1:{porta}/json/list");
                    var arr = JsonNode.Parse(json)?.AsArray();
                    var page = arr?.FirstOrDefault(n => n?["type"]?.GetValue<string>() == "page");
                    wsUrl = page?["webSocketDebuggerUrl"]?.GetValue<string>();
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

            await s._ws.ConnectAsync(new Uri(wsUrl), CancellationToken.None);
            await s.EnviarAsync("Page.enable");
            await s.EnviarAsync("Network.enable");
            await s.EnviarAsync("Runtime.enable");
            return s;
        }

        public async Task<JsonElement> EnviarAsync(string metodo, object? parametros = null, int timeoutMs = 20_000)
        {
            var id = Interlocked.Increment(ref _seq);
            var payload = JsonSerializer.Serialize(new { id, method = metodo, @params = parametros ?? new { } });
            await _ws.SendAsync(Encoding.UTF8.GetBytes(payload), WebSocketMessageType.Text, true, CancellationToken.None);

            using var cts = new CancellationTokenSource(timeoutMs);
            var buffer = new byte[64 * 1024];
            while (!cts.IsCancellationRequested)
            {
                using var ms = new MemoryStream();
                WebSocketReceiveResult r;
                do
                {
                    r = await _ws.ReceiveAsync(buffer, cts.Token);
                    if (r.MessageType == WebSocketMessageType.Close) throw new IOException("CDP fechou");
                    ms.Write(buffer, 0, r.Count);
                } while (!r.EndOfMessage);

                var doc = JsonDocument.Parse(ms.ToArray()).RootElement.Clone();
                if (doc.TryGetProperty("method", out var mProp))
                {
                    var m = mProp.GetString();
                    if (m == "Network.loadingFailed" && doc.TryGetProperty("params", out var p) && p.TryGetProperty("errorText", out var err))
                        FalhasRede.Add(err.GetString() ?? "");
                    continue;
                }
                if (doc.TryGetProperty("id", out var idProp) && idProp.GetInt32() == id)
                    return doc;
            }
            throw new TimeoutException($"Timeout CDP em {metodo}");
        }

        public async Task<(string Url, string Title, string Texto)> LerPaginaAsync()
        {
            var r = await EnviarAsync("Runtime.evaluate", new
            {
                expression = "JSON.stringify({ url: location.href, title: document.title, text: document.body ? document.body.innerText : '' })",
                returnByValue = true
            });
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
            await EnviarAsync("Page.navigate", new { url });
            await Task.Delay(esperaMs);
            await LerPaginaAsync(); // drena eventos Network.loadingFailed pendentes no socket
        }

        public async Task RecarregarAsync(int esperaMs = 2500)
        {
            FalhasRede.Clear();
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

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Politicas_Chrome_URLBlocklist_BloqueiaComErroDePolitica_EAbasAbertas()
    {
        var chrome = LocalizarChromeOuEdge();
        var pasta = Path.Combine(Path.GetTempPath(), "foco-w04-sis-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        var aplicador = new AplicadorPoliticas(
            Path.Combine(pasta, "manifesto.json"),
            new RegistroWindowsPoliticas(permitirSistemaReal: false),
            AplicadorPoliticas.LocalizarDiretoriosFirefoxInstalados);

        // Garante que o hosts NÃO bloqueia example.com (prova pura de URLBlocklist vs DNS/hosts).
        Assert.False(EstaBloqueado("example.com"));

        await using var cdp = await CdpSessao.IniciarAsync(chrome);
        try
        {
            // 1. Controle antes: aba aberta carrega https://example.com normalmente
            await cdp.NavegarAsync("https://example.com", 3000);
            var antes = await cdp.LerPaginaAsync();
            Assert.Contains("Example Domain", antes.Title + " " + antes.Texto);
            await cdp.SalvarScreenshotAsync("politicas-1-aba-antes.png");

            // 2. Aplica políticas SEM encerrar o Chrome
            var res = aplicador.Aplicar(["example.com", "instagram.com", "youtube.com"]);
            Assert.Equal(0, res.Erros);
            var ffPolicies = @"C:\Program Files\Mozilla Firefox\distribution\policies.json";
            if (File.Exists(@"C:\Program Files\Mozilla Firefox\firefox.exe"))
            {
                Assert.True(File.Exists(ffPolicies), "Firefox real no runner deve receber policies.json durante bloqueio");
                Assert.Contains("*://*.instagram.com/*", File.ReadAllText(ffPolicies));
            }

            // Aguarda WatchRegistry do Chrome e verifica se aba já carregada parada permanece intacta até navegação/reload
            await Task.Delay(3000);
            var parada = await cdp.LerPaginaAsync();
            var paradaMantida = (parada.Title + " " + parada.Texto).Contains("Example Domain", StringComparison.OrdinalIgnoreCase);

            // Ao recarregar a aba já aberta (ou abrir nova navegação), Chrome bloqueia por política (ERR_BLOCKED_BY_ADMINISTRATOR)
            var bloqueou = false;
            var textoBloqueio = "";
            var falhasObservadas = new List<string>();
            for (var tentativa = 0; tentativa < 8; tentativa++)
            {
                await cdp.RecarregarAsync(2000);
                var pag = await cdp.LerPaginaAsync();
                falhasObservadas = [.. cdp.FalhasRede];
                textoBloqueio = pag.Texto;
                if (falhasObservadas.Any(f => f.Contains("ERR_BLOCKED_BY_ADMINISTRATOR", StringComparison.OrdinalIgnoreCase))
                    || textoBloqueio.Contains("ERR_BLOCKED_BY_ADMINISTRATOR", StringComparison.OrdinalIgnoreCase)
                    || textoBloqueio.Contains("blocked", StringComparison.OrdinalIgnoreCase))
                {
                    bloqueou = true;
                    break;
                }
            }
            Assert.True(bloqueou, $"Chrome deveria bloquear example.com por política. Falhas=[{string.Join(", ", falhasObservadas)}] Texto={textoBloqueio}");
            Assert.Contains(falhasObservadas, f => f.Contains("ERR_BLOCKED_BY_ADMINISTRATOR", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain("ERR_ADDRESS_INVALID", string.Join(" ", falhasObservadas) + " " + textoBloqueio);
            await cdp.SalvarScreenshotAsync("03-chrome-bloqueado-politica.png");

            // Captura chrome://policy para comprovar URLBlocklist e DnsOverHttpsMode=off ativos
            await cdp.NavegarAsync("chrome://policy", 2500);
            await cdp.SalvarScreenshotAsync("03b-chrome-politicas-ativas.png");

            // 3. Reverte políticas SEM encerrar o Chrome e confirma que a navegação volta a abrir
            var rev = aplicador.Reverter();
            Assert.Equal(0, rev.Erros);
            Assert.False(aplicador.TemManifesto);
            if (File.Exists(@"C:\Program Files\Mozilla Firefox\firefox.exe"))
                Assert.False(File.Exists(ffPolicies), "policies.json do Firefox real deve ser removido após reversão");

            var voltouDinamico = false;
            var swVolta = Stopwatch.StartNew();
            for (var tentativa = 0; tentativa < 8; tentativa++)
            {
                await cdp.NavegarAsync("https://example.com", 2000);
                var pag = await cdp.LerPaginaAsync();
                if ((pag.Title + " " + pag.Texto).Contains("Example Domain", StringComparison.OrdinalIgnoreCase))
                {
                    voltouDinamico = true;
                    break;
                }
            }
            swVolta.Stop();

            var voltouAposReloadPolitica = voltouDinamico;
            if (!voltouDinamico)
            {
                await cdp.NavegarAsync("chrome://policy", 1500);
                await cdp.EnviarAsync("Runtime.evaluate", new { expression = "(document.querySelector('#reload-policies') || document.querySelector('policy-app')?.shadowRoot?.querySelector('#reload-policies'))?.click()" });
                await Task.Delay(2000);
                await cdp.NavegarAsync("https://example.com", 2500);
                var pag2 = await cdp.LerPaginaAsync();
                voltouAposReloadPolitica = (pag2.Title + " " + pag2.Texto).Contains("Example Domain", StringComparison.OrdinalIgnoreCase);
            }

            // Confirma que uma nova instância do Chrome após reversão abre example.com de imediato (Registro limpo)
            await using var cdpNovo = await CdpSessao.IniciarAsync(chrome);
            await cdpNovo.NavegarAsync("https://example.com", 2500);
            var pagNovo = await cdpNovo.LerPaginaAsync();
            var voltouNovaInstancia = (pagNovo.Title + " " + pagNovo.Texto).Contains("Example Domain", StringComparison.OrdinalIgnoreCase);

            Assert.True(voltouNovaInstancia, "Após reverter políticas, nova instância do Chrome deve abrir example.com.");
            await cdpNovo.SalvarScreenshotAsync("politicas-3-depois-reverter.png");

            Registrar("politicas-chrome-resumo.png",
                $"'exe: {chrome}'; 'aba parada antes de reload permaneceu renderizada: {paradaMantida}'; 'falhas rede no reload: {string.Join(", ", falhasObservadas)}'; 'voltou dinamico sem reload manual: {voltouDinamico} ({swVolta.Elapsed.TotalSeconds:F1} s)'; 'voltou apos reload policy: {voltouAposReloadPolitica}'; 'voltou nova instancia: {voltouNovaInstancia}'");
        }
        finally
        {
            aplicador.Reverter();
            try { Directory.Delete(pasta, true); } catch { }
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

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Politicas_Drive_PendenciaW02_VerificaAcessoDriveComBloqueio()
    {
        var chrome = LocalizarChromeOuEdge();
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

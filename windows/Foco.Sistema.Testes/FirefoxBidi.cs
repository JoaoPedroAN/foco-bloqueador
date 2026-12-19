using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;

namespace Foco.Sistema.Testes;

/// <summary>Controle WebDriver BiDi de um Firefox headless com perfil descartável do runner.</summary>
internal sealed class FirefoxBidi(Process processo) : IAsyncDisposable
{
    private readonly ClientWebSocket _socket = new();
    private int _sequencia;
    private string _contexto = "";

    public static async Task<FirefoxBidi> IniciarAsync(string exe, string pasta)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var porta = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var destino = Directory.CreateDirectory(Path.Combine(pasta, $"perfil-{Guid.NewGuid():N}")).FullName;
        var inicio = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
        string[] args = ["-headless", "-wait-for-browser", "-no-remote", "-profile", destino,
            $"--remote-debugging-port={porta}", "about:blank"];
        foreach (var arg in args)
            inicio.ArgumentList.Add(arg);

        var processo = Process.Start(inicio) ?? throw new InvalidOperationException("Firefox não iniciou.");
        var firefox = new FirefoxBidi(processo);
        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            while (true)
            {
                using var teste = new TcpClient();
                try
                {
                    await teste.ConnectAsync(IPAddress.Loopback, porta, limite.Token);
                    break;
                }
                catch (SocketException) when (!processo.HasExited)
                {
                    await Task.Delay(200, limite.Token);
                }
            }
            await firefox._socket.ConnectAsync(new Uri($"ws://127.0.0.1:{porta}/session"), limite.Token);
            ExigirSucesso("session.new", await firefox.EnviarAsync("session.new", new { capabilities = new { } }));
            var arvore = ExigirSucesso("browsingContext.getTree",
                await firefox.EnviarAsync("browsingContext.getTree", new { maxDepth = 0 }));
            firefox._contexto = arvore.GetProperty("contexts")[0].GetProperty("context").GetString()!;
            return firefox;
        }
        catch
        {
            await firefox.DisposeAsync();
            throw;
        }
    }

    private Action<JsonElement>? _medirResposta;

    internal async Task InstalarPilotoAsync(string pasta)
    {
        const string metodo = "webExtension.install";
        ExigirSucesso(metodo, await EnviarAsync(metodo, new { extensionData = new { type = "path", path = pasta } }));
    }

    internal async Task<string> EmNovaAbaAsync(string url, Func<Task>? conferir = null)
    {
        const string criar = "browsingContext.create";
        var original = _contexto;
        var aba = ExigirSucesso(criar, await EnviarAsync(criar, new { type = "tab" })).GetProperty("context").GetString()!;
        try
        {
            _contexto = aba;
            await NavegarAsync(url);
            if (conferir != null) await conferir();
            return await UrlAtualAsync(default);
        }
        finally
        {
            _contexto = original;
            await EnviarAsync("browsingContext.close", new { context = aba });
            ExigirSucesso("browsingContext.activate", await EnviarAsync("browsingContext.activate", new { context = original }));
        }
    }

    internal async Task<string> UrlAtualAsync(CancellationToken ct)
    {
        const string arvore = "browsingContext.getTree";
        var dados = ExigirSucesso(arvore, await EnviarAsync(arvore, new { maxDepth = 0 }, ct));
        return dados.GetProperty("contexts").EnumerateArray().Single(c => c.GetProperty("context").GetString() == _contexto)
            .GetProperty("url").GetString()!;
    }

    internal async Task ObservarRespostasAsync(Action<JsonElement> medir)
    {
        const string metodo = "session.subscribe";
        ExigirSucesso(metodo, await EnviarAsync(metodo, new { events = new[] { "network.responseStarted" } }));
        _medirResposta = medir;
    }

    public Task<JsonElement> NavegarAsync(string url, CancellationToken ct = default) =>
        EnviarAsync("browsingContext.navigate", new { context = _contexto, url, wait = "complete" }, ct);

    public Task<string?> LerTextoAsync(CancellationToken ct = default) =>
        AvaliarTextoAsync("document.body.innerText", ct);

    public async Task<(string Url, int Status, bool TemTexto, string Rede)> LerDocumentoAsync(CancellationToken ct)
    {
        const string expressao = """
            JSON.stringify({
                url: location.href,
                status: performance.getEntriesByType("navigation")[0]?.responseStatus ?? 0,
                rede: performance.getEntriesByType("navigation").map(n => ({
                    dnsMs: n.domainLookupEnd - n.domainLookupStart,
                    conexaoMs: n.connectEnd - n.connectStart,
                    bytes: n.transferSize,
                    protocolo: n.nextHopProtocol
                })),
                temTexto: Boolean(document.body?.innerText.trim())
            })
            """;
        using var documento = JsonDocument.Parse(await AvaliarTextoAsync(expressao, ct) ?? "{}");
        var dados = documento.RootElement;
        return (dados.GetProperty("url").GetString()!, dados.GetProperty("status").GetInt32(),
            dados.GetProperty("temTexto").GetBoolean(), dados.GetProperty("rede").GetRawText());
    }

    internal async Task<string?> AvaliarTextoAsync(string expressao, CancellationToken ct)
    {
        const string metodo = "script.evaluate";
        var resposta = ExigirSucesso(metodo, await EnviarAsync(metodo, new
        {
            expression = expressao,
            target = new { context = _contexto },
            awaitPromise = false
        }, ct));
        return resposta.GetProperty("result").GetProperty("value").GetString();
    }

    public async Task SalvarScreenshotAsync(string nome)
    {
        if (ProvasDoRunner.PastaEvidencias is not { } pasta) return;
        var resultado = ExigirSucesso("browsingContext.captureScreenshot", await EnviarAsync(
            "browsingContext.captureScreenshot", new { context = _contexto }));
        Directory.CreateDirectory(pasta);
        await File.WriteAllBytesAsync(Path.Combine(pasta, nome),
            Convert.FromBase64String(resultado.GetProperty("data").GetString()!));
    }

    private async Task<JsonElement> EnviarAsync(string metodo, object parametros, CancellationToken ct = default)
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(20));
        var id = ++_sequencia;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { id, method = metodo, @params = parametros });
        await _socket.SendAsync(bytes, WebSocketMessageType.Text, true, limite.Token);

        var buffer = new byte[4096];
        while (true)
        {
            using var mensagem = new MemoryStream();
            WebSocketReceiveResult recebido;
            do
            {
                recebido = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), limite.Token);
                if (recebido.MessageType == WebSocketMessageType.Close) throw new IOException("Firefox fechou o WebDriver BiDi.");
                mensagem.Write(buffer, 0, recebido.Count);
            } while (!recebido.EndOfMessage);

            using var doc = JsonDocument.Parse(mensagem.ToArray());
            var resposta = doc.RootElement;
            if (_medirResposta != null && resposta.TryGetProperty("method", out var evento)
                && evento.GetString() == "network.responseStarted")
                _medirResposta(resposta.GetProperty("params").GetProperty("response"));
            if (resposta.TryGetProperty("id", out var atual) && atual.GetInt32() == id)
                return resposta.Clone();
        }
    }

    private static JsonElement ExigirSucesso(string metodo, JsonElement resposta) =>
        resposta.TryGetProperty("result", out var resultado)
            ? resultado
            : throw new InvalidOperationException($"{metodo}: {resposta}");

    public async ValueTask DisposeAsync()
    {
        _socket.Dispose();
        using (processo)
        {
            if (processo.HasExited) return;
            processo.Kill(entireProcessTree: true);
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await processo.WaitForExitAsync(limite.Token);
        }
    }
}

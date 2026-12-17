using System.IO.Pipes;
using System.Text;

namespace Foco.Nucleo;

/// <summary>Cliente do named pipe do serviço: uma linha JSON de ida, uma linha JSON de volta.</summary>
public static class ClientePipe
{
    public static async Task<string> EnviarAsync(string nomePipe, string linhaJson, TimeSpan limite)
    {
        using var cts = new CancellationTokenSource(limite);
        await using var cano = new NamedPipeClientStream(".", nomePipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        await cano.ConnectAsync(cts.Token);
        var utf8 = new UTF8Encoding(false);
        await using var escritor = new StreamWriter(cano, utf8, leaveOpen: true) { AutoFlush = true };
        using var leitor = new StreamReader(cano, utf8, leaveOpen: true);
        await escritor.WriteLineAsync(linhaJson.AsMemory(), cts.Token);
        var resposta = await leitor.ReadLineAsync(cts.Token);
        return resposta ?? throw new IOException("O serviço fechou o cano sem responder.");
    }
}

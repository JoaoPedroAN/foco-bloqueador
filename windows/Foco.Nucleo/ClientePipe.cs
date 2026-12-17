using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;

namespace Foco.Nucleo;

/// <summary>O servidor do cano não é o processo do serviço (possível "pipe squatting": outro programa criou um cano com o mesmo nome).</summary>
public sealed class ServidorDoPipeInvalidoException : ServicoIndisponivelException
{
    public ServidorDoPipeInvalidoException(string mensagem) : base(mensagem) { }
}

/// <summary>Cliente do named pipe do serviço: uma linha JSON de ida, uma linha JSON de volta.</summary>
public static class ClientePipe
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out uint serverProcessId);

    /// <summary>Número do processo que criou o cano (o servidor), ou null se não deu para saber.</summary>
    public static int? PidDoServidor(NamedPipeClientStream cano)
    {
        if (!OperatingSystem.IsWindows()) return null;
        return GetNamedPipeServerProcessId(cano.SafePipeHandle.DangerousGetHandle(), out var pid) ? (int)pid : null;
    }

    /// <param name="validarServidor">Recebe o PID do servidor do cano; se devolver falso, nada é enviado e lança <see cref="ServidorDoPipeInvalidoException"/>.</param>
    public static async Task<string> EnviarAsync(string nomePipe, string linhaJson, TimeSpan limite, Func<int, bool>? validarServidor = null)
    {
        using var cts = new CancellationTokenSource(limite);
        await using var cano = new NamedPipeClientStream(".", nomePipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        await cano.ConnectAsync(cts.Token);
        if (validarServidor is not null)
        {
            var pid = PidDoServidor(cano);
            if (pid is null || !validarServidor(pid.Value))
                throw new ServidorDoPipeInvalidoException($"O servidor do cano (processo {pid?.ToString() ?? "desconhecido"}) não é o serviço do Foco.");
        }
        var utf8 = new UTF8Encoding(false);
        await using var escritor = new StreamWriter(cano, utf8, leaveOpen: true) { AutoFlush = true };
        using var leitor = new StreamReader(cano, utf8, leaveOpen: true);
        await escritor.WriteLineAsync(linhaJson.AsMemory(), cts.Token);
        var resposta = await leitor.ReadLineAsync(cts.Token);
        return resposta ?? throw new IOException("O serviço fechou o cano sem responder.");
    }
}

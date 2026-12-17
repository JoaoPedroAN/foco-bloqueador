using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Foco.Nucleo;

namespace Foco.Sistema.Testes;

/// <summary>Os testes de sistema que mexem no hosts / serviço não rodam em paralelo (só existe um hosts).</summary>
[CollectionDefinition("Sistema", DisableParallelization = true)]
public class ColecaoSistema { }

/// <summary>Auxiliares dos testes de sistema do runner: comandos, DNS, hosts, evidências.</summary>
public static class ProvasDoRunner
{
    public static readonly string CaminhoHosts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
    public static string? PastaEvidencias => Environment.GetEnvironmentVariable("FOCO_EVIDENCIAS");
    public static string HashHosts() => HashArquivo(CaminhoHosts);

    /// <summary>Calcula SHA-256 tolerando leitura concorrente (ex.: serviço DNS do Windows lendo o hosts).</summary>
    public static string HashArquivo(string caminho)
    {
        for (var tentativa = 0; ; tentativa++)
        {
            try
            {
                using var fs = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return Convert.ToHexString(SHA256.HashData(fs));
            }
            catch (IOException) when (tentativa < 6) { Thread.Sleep(50); }
        }
    }

    public static string RaizDoRepositorio()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "ferramentas"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("pasta ferramentas");
    }

    /// <summary>Bloqueado = sem endereço de verdade (getaddrinfo dá NoData com 0.0.0.0 no hosts) ou só 0.0.0.0/::.</summary>
    public static bool EstaBloqueado(string host)
    {
        try { return Dns.GetHostAddresses(host).All(a => a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any)); }
        catch (System.Net.Sockets.SocketException e) when (e.SocketErrorCode == System.Net.Sockets.SocketError.NoData) { return true; }
    }

    public static bool EsperarAte(Func<bool> condicao, TimeSpan limite, int passoMs = 250)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < limite) { if (condicao()) return true; Thread.Sleep(passoMs); }
        return condicao();
    }

    public static (int Codigo, string Saida) Executar(string exe, string args, int timeoutMs = 120_000)
    {
        var psi = new ProcessStartInfo(exe, args) { RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        using var p = Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs)) { try { p.Kill(true); } catch { } }
        return (p.ExitCode, o.Result + e.Result);
    }

    /// <summary>Roda um comando PowerShell pelo print-teste.ps1 (PNG + log em FOCO_EVIDENCIAS); devolve o texto.</summary>
    public static string Registrar(string nomePng, string comando)
    {
        if (PastaEvidencias is null) return "";
        Directory.CreateDirectory(PastaEvidencias);
        var script = Path.Combine(RaizDoRepositorio(), "ferramentas", "print-teste.ps1");
        var saida = Path.Combine(PastaEvidencias, nomePng);
        Executar("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Comando \"{comando.Replace("\"", "\\\"")}\" -Saida \"{saida}\"");
        var log = Path.ChangeExtension(saida, ".log");
        return File.Exists(log) ? File.ReadAllText(log) : "";
    }

    public static async Task<JsonElement> Pipe(string nomePipe, object pedido, int segundos = 5)
    {
        var json = await ClientePipe.EnviarAsync(nomePipe, JsonSerializer.Serialize(pedido), TimeSpan.FromSeconds(segundos));
        return JsonDocument.Parse(json).RootElement.Clone();
    }
}

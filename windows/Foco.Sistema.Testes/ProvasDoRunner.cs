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

    /// <summary>
    /// Executa um script PowerShell como NT AUTHORITY\SYSTEM via tarefa agendada pontual no runner descartável.
    /// Permite simular medidas extremas (ex.: editar hosts ou parar serviço protegido) e garantir limpeza no finally.
    /// </summary>
    public static (int Codigo, string Saida) ExecutarComoSystem(string scriptPowerShell)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
            throw new InvalidOperationException("Recusado: ExecutarComoSystem só pode rodar no GitHub Actions.");
        var id = "FocoSys-" + Guid.NewGuid().ToString("N")[..10];
        var pasta = Path.Combine(Path.GetTempPath(), id);
        Directory.CreateDirectory(pasta);
        var ps1 = Path.Combine(pasta, "acao.ps1");
        var log = Path.Combine(pasta, "acao.log");
        var codigoArq = Path.Combine(pasta, "acao.exit");
        var corpo = $$"""
            $ErrorActionPreference = 'Continue'
            try {
              {{scriptPowerShell}}
              $code = if ($null -ne $LASTEXITCODE) { $LASTEXITCODE } else { 0 }
            } catch {
              $_ | Out-String | Add-Content -LiteralPath '{{log}}'
              $code = 1
            }
            Set-Content -LiteralPath '{{codigoArq}}' -Value $code
            """;
        File.WriteAllText(ps1, corpo, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        try
        {
            var tr = $"powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"{ps1}\"";
            var criar = Executar("schtasks.exe", $"/Create /TN \"{id}\" /TR \"{tr.Replace("\"", "\\\"")}\" /SC ONCE /ST 00:00 /RU SYSTEM /RL HIGHEST /F");
            if (criar.Codigo != 0) return (criar.Codigo, criar.Saida);
            var rodar = Executar("schtasks.exe", $"/Run /TN \"{id}\"");
            if (rodar.Codigo != 0) return (rodar.Codigo, rodar.Saida);
            EsperarAte(() => File.Exists(codigoArq), TimeSpan.FromSeconds(45), 200);
            var exit = File.Exists(codigoArq) && int.TryParse(File.ReadAllText(codigoArq).Trim(), out var c) ? c : 1;
            var saida = File.Exists(log) ? File.ReadAllText(log) : "";
            return (exit, saida);
        }
        finally
        {
            Executar("schtasks.exe", $"/Delete /TN \"{id}\" /F");
            try { Directory.Delete(pasta, true); } catch { }
        }
    }

    /// <summary>
    /// Para o serviço como SYSTEM pausando a tarefa vigia durante o ensaio (usado apenas por testes que simulam estado parado
    /// sem interferência do vigia; ao religar o serviço, o laço de 5 s recria a tarefa vigia).
    /// </summary>
    public static void PararServicoSemVigiaComoSystem(string nomeServico, string nomeTarefaVigia)
    {
        var r = ExecutarComoSystem(
            $"schtasks.exe /End /TN \"{nomeTarefaVigia}\" 2>$null; " +
            $"schtasks.exe /Delete /TN \"{nomeTarefaVigia}\" /F 2>$null; " +
            $"Get-CimInstance Win32_Process -Filter \"Name='Foco.Servico.exe'\" | Where-Object {{ $_.CommandLine -like '*--vigia*' }} | ForEach-Object {{ Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }}; " +
            $"sc.exe stop {nomeServico} | Out-Null");
        Assert.Equal(0, r.Codigo);
    }

    public static async Task<JsonElement> Pipe(string nomePipe, object pedido, int segundos = 5)
    {
        var json = await ClientePipe.EnviarAsync(nomePipe, JsonSerializer.Serialize(pedido), TimeSpan.FromSeconds(segundos));
        return JsonDocument.Parse(json).RootElement.Clone();
    }
}

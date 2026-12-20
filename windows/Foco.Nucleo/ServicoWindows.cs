using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Foco.Nucleo;

/// <summary>Consultas só de leitura ao gerenciador de serviços do Windows (qualquer usuário pode fazer).</summary>
public static class ServicoWindows
{
    /// <summary>PID do processo do serviço em execução (<c>sc queryex</c>), ou null se não existe ou está parado.</summary>
    public static int? PidDoServico(string nome)
    {
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), $"queryex {nome}") { RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, UseShellExecute = false };
            using var p = Process.Start(psi);
            if (p is null) return null;
            var saida = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(5000)) { try { p.Kill(); } catch (InvalidOperationException) { } return null; }
            var m = Regex.Match(saida, @"\bPID\s*:\s*(\d+)");
            return m.Success && int.Parse(m.Groups[1].Value) is var pid and > 0 ? pid : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
    }
}

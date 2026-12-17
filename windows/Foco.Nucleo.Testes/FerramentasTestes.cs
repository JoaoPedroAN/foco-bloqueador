using System.Diagnostics;

namespace Foco.Nucleo.Testes;

public class FerramentasTestes
{
    private static string RaizDoRepositorio()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "ferramentas")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Pasta 'ferramentas' não encontrada.");
    }

    // Regressão (F00, rodada 2): print-teste.ps1 cortava o fim das linhas de 120 colunas.
    [Fact]
    public void Ferramentas_PrintTeste_LarguraComporta120Colunas()
    {
        var script = Path.Combine(RaizDoRepositorio(), "ferramentas", "testes", "print-teste.Tests.ps1");
        var psi = new ProcessStartInfo("powershell.exe",
            $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"")
        { RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        var saida = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.True(p.ExitCode == 0, saida);
    }
}

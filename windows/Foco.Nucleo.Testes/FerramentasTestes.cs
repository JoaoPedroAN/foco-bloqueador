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

    [Fact]
    public void R4_ProcessoSemModeloFixo()
    {
        var codigo = File.ReadAllText(Path.Combine(RaizDoRepositorio(), "windows", "Foco.Servico", "AplicadorEndurecimento.cs"));
        Assert.DoesNotContain("O:SYD:(A;;0x1FFFFF;;;SY)(A;;0x121411;;;BA)", codigo);
        Assert.Contains("GetKernelObjectSecurity", codigo);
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

    // W05: instalar serviço mexe no sistema; o script tem de recusar fora do Actions (e não criar nada).
    [Fact]
    public void Ferramentas_InstalarServico_RecusaForaDoActions()
    {
        var script = Path.Combine(RaizDoRepositorio(), "ferramentas", "instalar-servico.ps1");
        var psi = new ProcessStartInfo("powershell.exe",
            $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Exe \"C:\\nao-existe\\Foco.Servico.exe\" -Nome FocoServicoTesteRecusa")
        { RedirectStandardOutput = true, RedirectStandardError = true };
        psi.Environment["GITHUB_ACTIONS"] = "false";
        using var p = Process.Start(psi)!;
        var saida = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(2, p.ExitCode);
        Assert.Contains("Recusado", saida);
    }

    // Regressão (W06): capturar-tela.ps1 colava o -Saida absoluto à pasta atual (C:\...\C:\...) e falhava.
    // Só lê pixels da tela e grava num arquivo temporário; sem tela (sessão sem área de trabalho) o script falha e o teste não conta.
    [Fact]
    public void Ferramentas_CapturarTela_RespeitaCaminhoAbsolutoEmSaida()
    {
        var script = Path.Combine(RaizDoRepositorio(), "ferramentas", "capturar-tela.ps1");
        var pasta = Path.Combine(Path.GetTempPath(), "foco-captura-" + Guid.NewGuid().ToString("N"));
        var outraPastaAtual = Path.Combine(pasta, "cwd");
        Directory.CreateDirectory(outraPastaAtual);
        var destino = Path.Combine(pasta, "destino", "tela.png");
        try
        {
            var psi = new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Saida \"{destino}\"")
            { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = outraPastaAtual };
            using var p = Process.Start(psi)!;
            var saida = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit();
            Assert.True(p.ExitCode == 0, saida);
            Assert.True(File.Exists(destino), "o PNG deveria estar exatamente em " + destino + "\n" + saida);
            Assert.True(new FileInfo(destino).Length > 1000);
            // e nada foi criado colado na pasta atual
            Assert.Empty(Directory.GetDirectories(outraPastaAtual));
        }
        finally { try { Directory.Delete(pasta, true); } catch (IOException) { } }
    }
}

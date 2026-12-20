using System.Security.Principal;
using Microsoft.Extensions.Hosting.WindowsServices;

namespace Foco.Servico;

/// <summary>
/// Verifica o contexto real de execução do processo para impedir que adaptadores reais do Windows
/// (SDDL do serviço, ACL do hosts, SafeBoot, tarefa vigia e sc.exe) rodem fora do serviço Windows/SYSTEM ou do GitHub Actions.
/// </summary>
internal static class ContextoExecucao
{
    [ThreadStatic] private static bool recuperando;

    internal static int ComAutorizacaoPessoal(Foco.Nucleo.ConfigServico cfg, Func<int> operacao)
    {
        if (!AssistenteRecuperacao.Autorizado(cfg)) return 2;
        try { recuperando = true; return operacao(); }
        finally { recuperando = false; }
    }

    public static bool EhAutorizadoSistemaReal() => recuperando ||
        (OperatingSystem.IsWindows() && (WindowsServiceHelpers.IsWindowsService() || EhSystemAtual()))
        || string.Equals(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "true", StringComparison.Ordinal);

    public static void ExigirAutorizacaoSistemaReal(string operacao)
    {
        if (!EhAutorizadoSistemaReal())
            throw new InvalidOperationException($"Recusado: {operacao} só é permitido no serviço Windows/SYSTEM ou no GitHub Actions.");
    }

    private static bool EhSystemAtual()
    {
        try { return WindowsIdentity.GetCurrent().IsSystem; }
        catch { return false; }
    }
}

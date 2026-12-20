using Foco.Nucleo;
using Microsoft.Win32;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;

namespace Foco.Servico;

// Somente o pacote pessoal gera dono.txt. Não há caminhos, scripts ou comandos fornecidos pelo cliente.
internal static class AssistenteRecuperacao
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr janela, string texto, string titulo, uint flags);

    private static int Mostrar(string texto, uint flags = 0x40) => MessageBox(IntPtr.Zero, texto, "Foco — Recuperação offline", flags);

    internal static int Abrir(ConfigServico cfg)
    {
        if (cfg != ConfigServico.Producao || !OperatingSystem.IsWindows() || !LocalCorreto()) return 2;
        try
        {
            using var identidade = WindowsIdentity.GetCurrent();
            if (!new WindowsPrincipal(identidade).IsInRole(WindowsBuiltInRole.Administrator))
            {
                using var processo = Process.Start(new ProcessStartInfo(Executavel, "--assistente")
                    { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(Executavel)! });
                if (processo == null) return 2;
                processo.WaitForExit();
                return processo.ExitCode;
            }
            var resposta = Mostrar("Use somente com o serviço parado ou ausente.\n\nSim: devolver apenas a conexão, mesmo durante uma sessão.\nNão: limpar os bloqueios após o fim confirmado.\nCancelar: sair sem alterar nada.\n\nNenhuma opção desinstala o Foco.", 0x223);
            if (resposta is not (6 or 7)) return 2;
            var resultado = RecuperacaoOffline.Executar(cfg, resposta == 6 ? "--recuperar-rede" : "--recuperar");
            Mostrar(resultado switch
            {
                0 when resposta == 6 => "Configuração de rede do Foco devolvida. Isso não encerra a sessão nem confirma acesso à internet.",
                0 => "Não há bloqueios pendentes de hosts ou DNS. Atualize páginas de erro manualmente. O Foco continua instalado.",
                1 => "Ainda há pendências. Preserve os arquivos e tente novamente após reconectar as placas de rede.",
                _ => "Não foi possível confirmar a instalação, a parada ou o prazo. Não force a remoção. Consulte a ajuda offline."
            }, resultado == 0 ? 0x40u : 0x30u);
            return resultado;
        }
        catch (Exception) { Mostrar("Recuperação não confirmada. Consulte a ajuda offline.", 0x30); return 2; }
    }

    private static string Executavel => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "FocoBloqueador", "servico", "Foco.Servico.exe");
    private static bool LocalCorreto() => string.Equals(Environment.ProcessPath, Executavel, StringComparison.OrdinalIgnoreCase);

    private static bool Protegida(DirectoryInfo pasta)
    {
        var acl = pasta.GetAccessControl();
        var sids = new HashSet<string> { "S-1-5-18", "S-1-5-32-544" };
        if (!acl.AreAccessRulesProtected || !sids.Contains(acl.GetOwner(typeof(SecurityIdentifier))!.Value)) return false;
        foreach (FileSystemAccessRule regra in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            if (regra.AccessControlType != AccessControlType.Allow || regra.FileSystemRights != FileSystemRights.FullControl ||
                !sids.Remove(regra.IdentityReference.Value)) return false;
        return sids.Count == 0 && !pasta.EnumerateFileSystemInfos().Any(i => i.Attributes.HasFlag(FileAttributes.ReparsePoint));
    }

    internal static bool Autorizado(ConfigServico cfg)
    {
        if (cfg != ConfigServico.Producao || !LocalCorreto()) return false;
        using var identidade = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identidade).IsInRole(WindowsBuiltInRole.Administrator)) return false;
        var dados = new DirectoryInfo(cfg.PastaDados);
        var comum = new DirectoryInfo(Path.Combine(dados.Parent!.FullName, "FocoCompartilhado"));
        var servico = new FileInfo(Executavel);
        FileSystemInfo[] itens = [dados, comum, servico, servico.Directory!, servico.Directory!.Parent!, new FileInfo(AplicadorHosts.CaminhoHostsDoWindows)];
        if (itens.Any(i => !i.Exists || i.Attributes.HasFlag(FileAttributes.ReparsePoint)) || !Protegida(dados) || !Protegida(comum)) return false;
        using var arquivo = servico.OpenRead();
        var esperado = identidade.User!.Value + ":" + Convert.ToHexString(SHA256.HashData(arquivo));
        return File.ReadAllText(Path.Combine(cfg.PastaDados, "dono.txt")) == esperado;
    }

    internal static bool ParadoOuAusente(string nome)
    {
        using var chave = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + nome);
        try
        {
            using var controle = new ServiceController(nome);
            return controle.Status == ServiceControllerStatus.Stopped &&
                string.Equals(chave?.GetValue("ImagePath") as string, $"\"{Executavel}\"", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(chave?.GetValue("ObjectName") as string, "LocalSystem", StringComparison.OrdinalIgnoreCase);
        }
        catch (InvalidOperationException e) when (e.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode: 1060 })
        {
            return chave == null;
        }
    }
}

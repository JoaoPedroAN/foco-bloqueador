using System.Security.AccessControl;
using System.Security.Principal;

namespace Foco.Servico;

/// <summary>
/// Constrói e valida a ACL do arquivo hosts durante a sessão: DACL protegida (sem herança) concedendo escrita/exclusão/alteração
/// exclusivamente ao SYSTEM e apenas leitura/execução aos administradores, usuários e serviços de rede/DNS.
/// </summary>
public static class EndurecimentoHosts
{
    public const FileSystemRights DireitosRestritosAoSystem =
        FileSystemRights.Write | FileSystemRights.Delete | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

    private static readonly WellKnownSidType[] SidsLeitura =
    [
        WellKnownSidType.BuiltinAdministratorsSid,
        WellKnownSidType.BuiltinUsersSid,
        WellKnownSidType.AuthenticatedUserSid,
        WellKnownSidType.InteractiveSid,
        WellKnownSidType.NetworkServiceSid,
        WellKnownSidType.LocalServiceSid,
    ];

    /// <summary>Cria a FileSecurity endurecida (pública para conferência em testes unitários sem tocar no arquivo real).</summary>
    public static FileSecurity CriarSeguranca()
    {
        var seg = new FileSecurity();
        // Protegida e somente Allow: o token de LocalSystem contém BuiltinAdministrators e AuthenticatedUsers,
        // portanto um Deny para BA/AU bloquearia o próprio SYSTEM. Sem herança e sem Allow de escrita, apenas SYSTEM grava.
        seg.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

        seg.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            FileSystemRights.FullControl, AccessControlType.Allow));

        foreach (var sid in SidsLeitura)
            seg.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid, null), FileSystemRights.ReadAndExecute, AccessControlType.Allow));

        return seg;
    }

    public static bool EhSegurancaEndurecida(FileSecurity seg)
    {
        if (!seg.AreAccessRulesProtected) return false;

        var regras = seg.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
        var sistema = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var autenticados = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);
        var todos = new SecurityIdentifier(WellKnownSidType.WorldSid, null);

        foreach (var r in regras.Where(r => r.AccessControlType == AccessControlType.Deny))
        {
            if (r.IdentityReference.Equals(sistema)
                || r.IdentityReference.Equals(admins)
                || r.IdentityReference.Equals(autenticados)
                || r.IdentityReference.Equals(todos))
                return false;
        }

        var allowSy = regras.FirstOrDefault(r => r.AccessControlType == AccessControlType.Allow && r.IdentityReference.Equals(sistema));
        if (allowSy is null || !allowSy.FileSystemRights.HasFlag(FileSystemRights.FullControl)) return false;

        foreach (var r in regras.Where(r => r.AccessControlType == AccessControlType.Allow && !r.IdentityReference.Equals(sistema)))
        {
            if ((r.FileSystemRights & DireitosRestritosAoSystem) != 0) return false;
        }

        return true;
    }
}

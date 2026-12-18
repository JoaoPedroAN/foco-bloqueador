using System.Security.AccessControl;
using System.Security.Principal;

namespace Foco.Servico;

/// <summary>
/// Constrói e valida a ACL do arquivo hosts durante a sessão: escrita/exclusão/alteração de permissão negadas
/// a administradores e usuários, leitura preservada para o DNS do Windows e controle total exclusivo ao SYSTEM.
/// </summary>
public static class EndurecimentoHosts
{
    public const FileSystemRights DireitosNegados =
        FileSystemRights.Write | FileSystemRights.Delete | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

    private static readonly WellKnownSidType[] SidsBloqueados =
    [
        WellKnownSidType.BuiltinAdministratorsSid,
        WellKnownSidType.BuiltinUsersSid,
        WellKnownSidType.AuthenticatedUserSid,
        WellKnownSidType.InteractiveSid,
    ];

    private static readonly WellKnownSidType[] SidsLeitura =
    [
        WellKnownSidType.BuiltinAdministratorsSid,
        WellKnownSidType.BuiltinUsersSid,
        WellKnownSidType.AuthenticatedUserSid,
        WellKnownSidType.NetworkServiceSid,
        WellKnownSidType.LocalServiceSid,
    ];

    /// <summary>Cria a FileSecurity endurecida (pública para conferência em testes unitários sem tocar no arquivo real).</summary>
    public static FileSecurity CriarSeguranca()
    {
        var seg = new FileSecurity();
        seg.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

        // Negações sempre antes (ordem canônica). Nunca negar ReadData ou Synchronize para não travar resolução DNS.
        foreach (var sid in SidsBloqueados)
            seg.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid, null), DireitosNegados, AccessControlType.Deny));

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
        var primeiroAllow = regras.FindIndex(r => r.AccessControlType == AccessControlType.Allow);
        if (primeiroAllow <= 0) return false;

        for (var i = primeiroAllow; i < regras.Count; i++)
            if (regras[i].AccessControlType == AccessControlType.Deny) return false;

        var sistema = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        foreach (var sidTipo in SidsBloqueados)
        {
            var sid = new SecurityIdentifier(sidTipo, null);
            var deny = regras.FirstOrDefault(r => r.AccessControlType == AccessControlType.Deny && r.IdentityReference.Equals(sid));
            if (deny is null || (deny.FileSystemRights & DireitosNegados) != DireitosNegados) return false;
            if (deny.FileSystemRights.HasFlag(FileSystemRights.ReadData) || deny.FileSystemRights.HasFlag(FileSystemRights.Synchronize))
                return false;
        }

        var allowSy = regras.FirstOrDefault(r => r.AccessControlType == AccessControlType.Allow && r.IdentityReference.Equals(sistema));
        if (allowSy is null || !allowSy.FileSystemRights.HasFlag(FileSystemRights.FullControl)) return false;

        foreach (var r in regras.Where(r => r.AccessControlType == AccessControlType.Allow && !r.IdentityReference.Equals(sistema)))
        {
            if ((r.FileSystemRights & DireitosNegados) != 0) return false;
        }

        return true;
    }
}

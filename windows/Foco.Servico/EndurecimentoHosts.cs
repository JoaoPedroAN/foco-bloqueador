using System.Security.AccessControl;
using System.Security.Principal;
using Foco.Nucleo;

namespace Foco.Servico;

/// <summary>
/// Constrói e valida a ACL do arquivo hosts durante a sessão: DACL protegida (sem herança) concedendo escrita/exclusão/alteração
/// exclusivamente ao SYSTEM e apenas leitura/execução aos administradores, usuários e serviços de rede/DNS,
/// além de fornecer descritor padrão seguro conhecido do Windows para recuperação sem manifesto/backup.
/// </summary>
public static class EndurecimentoHosts
{
    public const FileSystemRights DireitosRestritosAoSystem =
        FileSystemRights.Write
        | FileSystemRights.Delete
        | FileSystemRights.DeleteSubdirectoriesAndFiles
        | FileSystemRights.ChangePermissions
        | FileSystemRights.TakeOwnership;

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

    /// <summary>SDDL padrão seguro conhecido do Windows para o arquivo hosts (permite escrita de SYSTEM e Admins, leitura aos usuários).</summary>
    public static string SddlPadraoSeguro()
    {
        var seg = new FileSecurity();
        seg.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
        seg.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            FileSystemRights.FullControl, AccessControlType.Allow));
        seg.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            FileSystemRights.FullControl, AccessControlType.Allow));
        seg.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
            FileSystemRights.ReadAndExecute, AccessControlType.Allow));
        return seg.GetSecurityDescriptorSddlForm(AccessControlSections.Access)
            ?? "D:(A;;FA;;;SY)(A;;FA;;;BA)(A;;0x1200a9;;;BU)";
    }

    public static bool EhSegurancaEndurecida(FileSecurity seg)
    {
        if (!seg.AreAccessRulesProtected) return false;

        var regras = seg.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
        var sistema = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var todos = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
        var sidsLeitura = SidsLeitura.Select(s => new SecurityIdentifier(s, null)).ToArray();

        foreach (var r in regras.Where(r => r.AccessControlType == AccessControlType.Deny))
        {
            if (r.IdentityReference.Equals(sistema)
                || r.IdentityReference.Equals(todos)
                || sidsLeitura.Any(s => r.IdentityReference.Equals(s)))
                return false;
        }

        FileSystemRights direitosSy = 0;
        var direitosPorSid = new Dictionary<SecurityIdentifier, FileSystemRights>();
        foreach (var r in regras.Where(r => r.AccessControlType == AccessControlType.Allow))
        {
            if (r.IdentityReference is not SecurityIdentifier sid) continue;
            if (sid.Equals(sistema))
            {
                direitosSy |= r.FileSystemRights;
                continue;
            }

            if ((r.FileSystemRights & DireitosRestritosAoSystem) != 0)
                return false;

            direitosPorSid[sid] = direitosPorSid.GetValueOrDefault(sid) | r.FileSystemRights;
        }

        if ((direitosSy & FileSystemRights.FullControl) != FileSystemRights.FullControl)
            return false;

        foreach (var sid in sidsLeitura)
        {
            if (!direitosPorSid.TryGetValue(sid, out var dir) || (dir & FileSystemRights.ReadAndExecute) != FileSystemRights.ReadAndExecute)
                return false;
        }

        return true;
    }

    public static bool EhSddlValido(string? sddl) => MontadorEndurecimento.EhSddlServicoValido(sddl);

    public static bool SddlEquivalente(string? sddlAtual, string? sddlEsperado) =>
        MontadorEndurecimento.SddlServicoEquivalente(sddlAtual, sddlEsperado);
}

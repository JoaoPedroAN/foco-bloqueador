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

    /// <summary>Valida sintaxe e semântica de um SDDL de DACL do arquivo hosts (presença de D: e ao menos 1 regra de acesso válida).</summary>
    public static bool EhSddlValido(string? sddl) =>
        TentarAnalisarFileSecurity(sddl, out _);

    /// <summary>Compara dois SDDLs do arquivo hosts por proteção da DACL e direitos efetivos equivalentes por (Tipo, SID).</summary>
    public static bool SddlEquivalente(string? sddlAtual, string? sddlEsperado)
    {
        if (!TentarAnalisarFileSecurity(sddlAtual, out var fsAtual)
            || !TentarAnalisarFileSecurity(sddlEsperado, out var fsEsperado))
            return false;

        if (fsAtual.AreAccessRulesProtected != fsEsperado.AreAccessRulesProtected)
            return false;

        var mapaAtual = ExtrairMapaDireitos(fsAtual);
        var mapaEsperado = ExtrairMapaDireitos(fsEsperado);
        if (mapaAtual.Count != mapaEsperado.Count) return false;

        foreach (var (chave, esperado) in mapaEsperado)
        {
            if (!mapaAtual.TryGetValue(chave, out var atual) || atual != esperado)
                return false;
        }

        return true;
    }

    private static bool TentarAnalisarFileSecurity(string? sddl, out FileSecurity fs)
    {
        fs = null!;
        if (string.IsNullOrWhiteSpace(sddl)) return false;
        var texto = sddl.Trim();
        if (!MontadorEndurecimento.EhEstruturaSddlValida(texto)) return false;

        try
        {
            var seg = new FileSecurity();
            seg.SetSecurityDescriptorSddlForm(texto, AccessControlSections.Access);
            if (seg.GetAccessRules(true, true, typeof(SecurityIdentifier)).Count == 0)
                return false;
            fs = seg;
            return true;
        }
        catch (Exception e) when (e is ArgumentException or FormatException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static Dictionary<(AccessControlType Tipo, SecurityIdentifier Sid), uint> ExtrairMapaDireitos(FileSecurity seg)
    {
        var mapa = new Dictionary<(AccessControlType Tipo, SecurityIdentifier Sid), uint>();
        foreach (FileSystemAccessRule r in seg.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (r.IdentityReference is not SecurityIdentifier sid) continue;
            var raw = unchecked((uint)r.FileSystemRights);
            var norm = ExpandirDireitosArquivo(raw) & 0x0FFFFFFFu;
            var chave = (r.AccessControlType, sid);
            mapa[chave] = mapa.GetValueOrDefault(chave) | norm;
        }
        return mapa;
    }

    private static uint ExpandirDireitosArquivo(uint raw)
    {
        var m = raw;
        if ((raw & 0x10000000u) != 0) m |= (uint)FileSystemRights.FullControl;
        if ((raw & 0x80000000u) != 0) m |= (uint)(FileSystemRights.Read | FileSystemRights.Synchronize);
        if ((raw & 0x40000000u) != 0) m |= (uint)(FileSystemRights.Write | FileSystemRights.Synchronize);
        if ((raw & 0x20000000u) != 0) m |= (uint)(FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize);
        return m;
    }
}

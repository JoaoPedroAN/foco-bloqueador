using System.Globalization;

namespace Foco.Nucleo;

/// <summary>
/// Regras puras do endurecimento W08: SDDL do serviço (DACL protegida que concede SERVICE_STOP, DELETE, WRITE_DAC e afins
/// apenas ao SYSTEM e define O:SY quando aplicável, restringindo administradores e usuários a consulta/leitura/início),
/// descritor padrão seguro conhecido do Windows e validação estrita de nomes e direitos efetivos.
/// </summary>
public static class MontadorEndurecimento
{
    // Nota de segurança Windows: o token de LocalSystem (SY) inclui BuiltinAdministrators (BA) e AuthenticatedUsers (AU).
    // Nunca adicionar ACE Deny para BA/AU/WD; usar DACL protegida (D:P) somente Allow garante trava efetiva sem bloquear o SYSTEM.
    private const string DaclServicoEndurecido =
        "D:P" +
        "(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)" +
        "(A;;CCLCSWRPLOCRRC;;;BA)" +
        "(A;;CCLCSWLOCRRC;;;AU)" +
        "(A;;CCLCSWLOCRRC;;;BU)" +
        "(A;;CCLCSWLOCRRC;;;IU)" +
        "(A;;CCLCSWLOCRRC;;;SU)";

    private const string DaclServicoPadraoSeguro =
        "D:" +
        "(A;;CCLCSWRPWPDTLOCRRC;;;SY)" +
        "(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)" +
        "(A;;CCLCSWLOCRRC;;;IU)" +
        "(A;;CCLCSWLOCRRC;;;SU)";

    private const uint ServiceQueryConfig = 0x0001;
    private const uint ServiceChangeConfig = 0x0002;
    private const uint ServiceQueryStatus = 0x0004;
    private const uint ServiceEnumDependents = 0x0008;
    private const uint ServiceStart = 0x0010;
    private const uint ServiceStop = 0x0020;
    private const uint ServicePauseContinue = 0x0040;
    private const uint ServiceInterrogate = 0x0080;
    private const uint ServiceUserDefinedControl = 0x0100;
    private const uint StandardDelete = 0x00010000;
    private const uint StandardReadControl = 0x00020000;
    private const uint StandardWriteDac = 0x00040000;
    private const uint StandardWriteOwner = 0x00080000;

    private const uint GenericReadBit = 0x80000000;
    private const uint GenericWriteBit = 0x40000000;
    private const uint GenericExecuteBit = 0x20000000;
    private const uint GenericAllBit = 0x10000000;

    private const uint ServiceAllAccess =
        ServiceQueryConfig | ServiceChangeConfig | ServiceQueryStatus | ServiceEnumDependents
        | ServiceStart | ServiceStop | ServicePauseContinue | ServiceInterrogate | ServiceUserDefinedControl
        | StandardDelete | StandardReadControl | StandardWriteDac | StandardWriteOwner;

    private const uint DireitosRestritosAoSystemMask =
        ServiceChangeConfig | ServiceStop | ServicePauseContinue | StandardDelete | StandardWriteDac | StandardWriteOwner;

    private const uint DireitosLeituraUsuario =
        ServiceQueryConfig | ServiceQueryStatus | ServiceEnumDependents | ServiceInterrogate | ServiceUserDefinedControl | StandardReadControl;

    private const uint DireitosLeituraInicioAdmin =
        DireitosLeituraUsuario | ServiceStart;

    private static readonly Dictionary<string, uint> MapaDireitosSddl = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CC"] = ServiceQueryConfig,
        ["DC"] = ServiceChangeConfig,
        ["LC"] = ServiceQueryStatus,
        ["SW"] = ServiceEnumDependents,
        ["RP"] = ServiceStart,
        ["WP"] = ServiceStop,
        ["DT"] = ServicePauseContinue,
        ["LO"] = ServiceInterrogate,
        ["CR"] = ServiceUserDefinedControl,
        ["SD"] = StandardDelete,
        ["RC"] = StandardReadControl,
        ["WD"] = StandardWriteDac,
        ["WO"] = StandardWriteOwner,
        ["GA"] = GenericAllBit,
        ["GR"] = GenericReadBit,
        ["GW"] = GenericWriteBit,
        ["GX"] = GenericExecuteBit,
    };

    public static void ValidarNomeServicoPermitido(string? nome)
    {
        if (!string.Equals(nome, ConfigServico.Producao.NomeServico, StringComparison.Ordinal)
            && !string.Equals(nome, ConfigServico.Dev.NomeServico, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Nome de serviço fora do escopo permitido pelo Foco: '{nome}'.");
        }
    }

    public static void ValidarNomeTarefaVigiaPermitido(string? nome)
    {
        if (!string.Equals(nome, ConfigServico.Producao.NomeTarefaVigia, StringComparison.Ordinal)
            && !string.Equals(nome, ConfigServico.Dev.NomeTarefaVigia, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Nome de tarefa vigia fora do escopo permitido pelo Foco: '{nome}'.");
        }
    }

    /// <summary>
    /// Devolve o SDDL endurecido preservando Group (G:) e SACL (S:) originais, definindo Owner como SYSTEM (O:SY) quando
    /// o SDDL incluir seção de proprietário (impedindo WRITE_DAC implícito de BA como proprietário) e substituindo a DACL (D:).
    /// </summary>
    public static string SddlServicoEndurecido(string sddlOriginal)
    {
        if (string.IsNullOrWhiteSpace(sddlOriginal))
            throw new ArgumentException("SDDL original do serviço não pode ser vazio.", nameof(sddlOriginal));

        var (owner, group, dacl, sacl) = ExtrairSecoes(sddlOriginal.Trim());
        if (string.IsNullOrEmpty(dacl))
            throw new ArgumentException("SDDL original do serviço não contém seção DACL (D:).", nameof(sddlOriginal));

        var ownerEndurecido = string.IsNullOrEmpty(owner) ? "" : "O:SY";
        return $"{ownerEndurecido}{group}{DaclServicoEndurecido}{sacl}";
    }

    /// <summary>
    /// Descritor seguro padrão conhecido do Windows para restauração quando o manifesto e o backup são perdidos/corrompidos.
    /// Concede controle padrão de parada/remoção/alteração aos Administradores e preserva Group/SACL do descritor atual.
    /// </summary>
    public static string SddlServicoPadraoSeguro(string? sddlAtual = null)
    {
        if (string.IsNullOrWhiteSpace(sddlAtual))
            return DaclServicoPadraoSeguro;

        var (owner, group, _, sacl) = ExtrairSecoes(sddlAtual.Trim());
        var ownerRestaurado = string.IsNullOrEmpty(owner) ? "" : "O:BA";
        return $"{ownerRestaurado}{group}{DaclServicoPadraoSeguro}{sacl}";
    }

    /// <summary>
    /// Verifica se o SDDL atual usa proprietário SYSTEM (quando presente), DACL protegida concedendo controle total ao SYSTEM,
    /// leitura/início para administradores e leitura para usuários, sem permissões de parada/exclusão/alteração (inclusive via
    /// máscaras genéricas GA/GW/GX ou numéricas) e sem negações que atinjam o próprio SYSTEM.
    /// </summary>
    public static bool EhSddlServicoEndurecido(string? sddl)
    {
        if (string.IsNullOrWhiteSpace(sddl)) return false;
        var (owner, _, dacl, _) = ExtrairSecoes(sddl.Trim());
        if (string.IsNullOrEmpty(dacl)) return false;

        if (!string.IsNullOrEmpty(owner))
        {
            var ownerSid = NormalizarSid(owner[2..]);
            if (!string.Equals(ownerSid, "SY", StringComparison.OrdinalIgnoreCase))
                return false;
        }

        var idxParen = dacl.IndexOf('(');
        if (idxParen < 2) return false;
        var flagsDacl = dacl[2..idxParen];
        if (!flagsDacl.Contains('P', StringComparison.OrdinalIgnoreCase)) return false;

        var aces = ExtrairAces(dacl);
        if (aces.Count == 0) return false;

        var allowPorSid = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);

        foreach (var ace in aces)
        {
            if (!TentarAnalisarAce(ace, out var tipo, out var mascara, out var sid))
                return false;

            if (string.Equals(tipo, "D", StringComparison.OrdinalIgnoreCase))
            {
                if (sid is "SY" or "BA" or "AU" or "WD" or "BU" or "IU" or "SU")
                    return false;
                continue;
            }

            if (!string.Equals(tipo, "A", StringComparison.OrdinalIgnoreCase))
                continue;

            allowPorSid[sid] = allowPorSid.GetValueOrDefault(sid) | mascara;
        }

        if (!allowPorSid.TryGetValue("SY", out var maskSy) || (maskSy & ServiceAllAccess) != ServiceAllAccess)
            return false;

        foreach (var (sid, mask) in allowPorSid)
        {
            if (string.Equals(sid, "SY", StringComparison.OrdinalIgnoreCase)) continue;
            if ((mask & DireitosRestritosAoSystemMask) != 0)
                return false;
        }

        if (!allowPorSid.TryGetValue("BA", out var maskBa) || (maskBa & DireitosLeituraInicioAdmin) != DireitosLeituraInicioAdmin)
            return false;

        foreach (var sidUsuario in new[] { "AU", "BU", "IU", "SU" })
        {
            if (!allowPorSid.TryGetValue(sidUsuario, out var maskUsr) || (maskUsr & DireitosLeituraUsuario) != DireitosLeituraUsuario)
                return false;
        }

        return true;
    }

    private static bool TentarAnalisarAce(string ace, out string tipo, out uint mascaraEfetiva, out string sid)
    {
        tipo = "";
        mascaraEfetiva = 0;
        sid = "";
        var partes = ace.Trim('(', ')').Split(';');
        if (partes.Length != 6) return false;

        tipo = partes[0].Trim();
        sid = NormalizarSid(partes[5].Trim());
        if (string.IsNullOrEmpty(sid)) return false;

        var direitos = partes[2].Trim();
        if (string.IsNullOrEmpty(direitos)) return false;

        if (!TentarDecodificarDireitos(direitos, out var bruta))
            return false;

        mascaraEfetiva = ExpandirDireitosGenericos(bruta);
        return true;
    }

    private static bool TentarDecodificarDireitos(string direitos, out uint mask)
    {
        mask = 0;
        if (direitos.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return uint.TryParse(direitos[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out mask);

        if (uint.TryParse(direitos, NumberStyles.Integer, CultureInfo.InvariantCulture, out var dec))
        {
            mask = dec;
            return true;
        }

        if (direitos.Length % 2 != 0) return false;
        for (var i = 0; i < direitos.Length; i += 2)
        {
            var token = direitos.Substring(i, 2);
            if (!MapaDireitosSddl.TryGetValue(token, out var bit))
                return false;
            mask |= bit;
        }
        return true;
    }

    private static uint ExpandirDireitosGenericos(uint raw)
    {
        var m = raw;
        if ((raw & GenericAllBit) != 0) m |= ServiceAllAccess;
        if ((raw & GenericReadBit) != 0) m |= StandardReadControl | ServiceQueryConfig | ServiceQueryStatus | ServiceEnumDependents | ServiceInterrogate;
        if ((raw & GenericWriteBit) != 0) m |= StandardReadControl | ServiceChangeConfig;
        if ((raw & GenericExecuteBit) != 0) m |= StandardReadControl | ServiceStart | ServiceStop | ServicePauseContinue | ServiceUserDefinedControl;
        return m;
    }

    private static string NormalizarSid(string sid) => sid.ToUpperInvariant() switch
    {
        "S-1-5-18" => "SY",
        "S-1-5-32-544" => "BA",
        "S-1-5-11" => "AU",
        "S-1-5-32-545" => "BU",
        "S-1-5-4" => "IU",
        "S-1-5-6" => "SU",
        "S-1-1-0" => "WD",
        var outro => outro
    };

    private static (string Owner, string Group, string Dacl, string Sacl) ExtrairSecoes(string sddl)
    {
        var marcas = new List<(char Tipo, int Indice)>();
        var profundidade = 0;
        for (var i = 0; i < sddl.Length - 1; i++)
        {
            var c = sddl[i];
            if (c == '(') profundidade++;
            else if (c == ')' && profundidade > 0) profundidade--;
            else if (profundidade == 0 && sddl[i + 1] == ':' && c is 'O' or 'G' or 'D' or 'S')
                marcas.Add((c, i));
        }

        string owner = "", group = "", dacl = "", sacl = "";
        for (var i = 0; i < marcas.Count; i++)
        {
            var inicio = marcas[i].Indice;
            var fim = i + 1 < marcas.Count ? marcas[i + 1].Indice : sddl.Length;
            var trecho = sddl[inicio..fim];
            switch (marcas[i].Tipo)
            {
                case 'O': owner = trecho; break;
                case 'G': group = trecho; break;
                case 'D': dacl = trecho; break;
                case 'S': sacl = trecho; break;
            }
        }
        return (owner, group, dacl, sacl);
    }

    private static List<string> ExtrairAces(string dacl)
    {
        var aces = new List<string>();
        var inicio = -1;
        for (var i = 0; i < dacl.Length; i++)
        {
            if (dacl[i] == '(') inicio = i;
            else if (dacl[i] == ')' && inicio >= 0)
            {
                aces.Add(dacl[inicio..(i + 1)]);
                inicio = -1;
            }
        }
        return aces;
    }
}

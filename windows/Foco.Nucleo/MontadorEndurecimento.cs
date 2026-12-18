namespace Foco.Nucleo;

/// <summary>
/// Regras puras do endurecimento W08: SDDL do serviço (nega SERVICE_STOP, DELETE, WRITE_DAC e afins a administradores e usuários,
/// mantendo controle total apenas para SYSTEM) e validação estrita de nomes permitidos.
/// </summary>
public static class MontadorEndurecimento
{
    private const string DaclServicoEndurecido =
        "D:P" +
        "(D;;DCWPDTSDWDWO;;;BA)" +
        "(D;;DCWPDTSDWDWO;;;BU)" +
        "(D;;DCWPDTSDWDWO;;;AU)" +
        "(D;;DCWPDTSDWDWO;;;IU)" +
        "(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)" +
        "(A;;CCLCSWRPLOCRRC;;;BA)" +
        "(A;;CCLCSWLOCRRC;;;AU)" +
        "(A;;CCLCSWLOCRRC;;;BU)" +
        "(A;;CCLCSWLOCRRC;;;IU)" +
        "(A;;CCLCSWLOCRRC;;;SU)";

    private static readonly string[] SidsBloqueados = ["BA", "BU", "AU", "IU"];
    private static readonly string[] DireitosNegadosObrigatorios = ["DC", "WP", "SD", "WD", "WO"];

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
    /// Devolve o SDDL endurecido preservando Owner (O:), Group (G:) e SACL (S:) originais e substituindo a DACL (D:).
    /// </summary>
    public static string SddlServicoEndurecido(string sddlOriginal)
    {
        if (string.IsNullOrWhiteSpace(sddlOriginal))
            throw new ArgumentException("SDDL original do serviço não pode ser vazio.", nameof(sddlOriginal));

        var (owner, group, dacl, sacl) = ExtrairSecoes(sddlOriginal.Trim());
        if (string.IsNullOrEmpty(dacl))
            throw new ArgumentException("SDDL original do serviço não contém seção DACL (D:).", nameof(sddlOriginal));

        return $"{owner}{group}{DaclServicoEndurecido}{sacl}";
    }

    /// <summary>
    /// Verifica se o SDDL atual mantém negação de stop/delete/write_dac para admins e usuários antes de qualquer permissão
    /// e preserva controle total exclusivo ao SYSTEM.
    /// </summary>
    public static bool EhSddlServicoEndurecido(string? sddl)
    {
        if (string.IsNullOrWhiteSpace(sddl)) return false;
        var (_, _, dacl, _) = ExtrairSecoes(sddl.Trim());
        if (string.IsNullOrEmpty(dacl)) return false;

        var aces = ExtrairAces(dacl);
        if (aces.Count == 0) return false;

        var primeiroAllow = aces.FindIndex(a => a.StartsWith("(A;", StringComparison.OrdinalIgnoreCase));
        if (primeiroAllow <= 0) return false;

        // Nenhuma ACE de negação pode aparecer depois de uma Allow nem atingir SYSTEM ou Everyone.
        for (var i = 0; i < aces.Count; i++)
        {
            var ace = aces[i];
            var ehDeny = ace.StartsWith("(D;", StringComparison.OrdinalIgnoreCase);
            if (i >= primeiroAllow && ehDeny) return false;
            if (ehDeny && (TemSid(ace, "SY") || TemSid(ace, "WD"))) return false;
        }

        foreach (var sid in SidsBloqueados)
        {
            var deny = aces.FirstOrDefault(a => a.StartsWith("(D;", StringComparison.OrdinalIgnoreCase) && TemSid(a, sid));
            if (deny is null) return false;
            var direitos = DireitosAce(deny);
            if (DireitosNegadosObrigatorios.Any(d => !direitos.Contains(d, StringComparison.Ordinal)))
                return false;
        }

        var allowSy = aces.FirstOrDefault(a => a.StartsWith("(A;", StringComparison.OrdinalIgnoreCase) && TemSid(a, "SY"));
        if (allowSy is null) return false;
        var dirSy = DireitosAce(allowSy);
        if (!dirSy.Contains("WP", StringComparison.Ordinal)
            || !dirSy.Contains("SD", StringComparison.Ordinal)
            || !dirSy.Contains("WD", StringComparison.Ordinal)
            || !dirSy.Contains("WO", StringComparison.Ordinal))
            return false;

        foreach (var ace in aces.Where(a => a.StartsWith("(A;", StringComparison.OrdinalIgnoreCase) && !TemSid(a, "SY")))
        {
            var dir = DireitosAce(ace);
            if (DireitosNegadosObrigatorios.Any(d => dir.Contains(d, StringComparison.Ordinal)))
                return false;
        }

        return true;
    }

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

    private static bool TemSid(string ace, string sid) =>
        ace.EndsWith($";;;{sid})", StringComparison.OrdinalIgnoreCase);

    private static string DireitosAce(string ace)
    {
        var partes = ace.Trim('(', ')').Split(';');
        return partes.Length >= 3 ? partes[2] : "";
    }
}

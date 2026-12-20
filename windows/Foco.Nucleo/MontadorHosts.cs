using System.Text;
using System.Text.RegularExpressions;

namespace Foco.Nucleo;

/// <summary>Marcas que delimitam o bloco do Foco no arquivo hosts (seção 3.3: o build dev usa marcas próprias).</summary>
public sealed record MarcadoresHosts(string Inicio, string Fim)
{
    public static readonly MarcadoresHosts Producao = new("# FOCO-INICIO", "# FOCO-FIM");
    public static readonly MarcadoresHosts Dev = new("# FOCO-DEV-INICIO", "# FOCO-DEV-FIM");
    public static MarcadoresHosts Atual => Limites.EhBuildDev ? Dev : Producao;
}

/// <summary>
/// Monta e desmonta o bloco do Foco dentro do texto do arquivo hosts. Puro: só recebe e devolve texto
/// (o chamador lê e grava os bytes como Latin-1, que preserva qualquer byte, inclusive BOM e acentos).
/// Garantia: <c>Remover(Aplicar(x, lista)) == x</c>, caractere a caractere, e <c>Aplicar(x)</c> começa com <c>x</c>.
/// </summary>
public sealed class MontadorHosts
{
    private const string AvisoQuebra = " (acrescentou quebra de linha)";
    private const string Cabecalho = "# Bloco gerado pelo Foco Bloqueador. Nao edite: e removido ao fim da sessao.";
    private static readonly string[] SubdominiosComuns = ["www", "m", "mobile", "api", "i", "web"];
    private static readonly Regex LinhaDeEntrada = new(@"^(0\.0\.0\.0|::)[ \t]+\S+[ \t]*$", RegexOptions.Compiled);

    private readonly MarcadoresHosts _marcas;
    public MontadorHosts(MarcadoresHosts? marcadores = null) => _marcas = marcadores ?? MarcadoresHosts.Atual;

    private readonly record struct Linha(string Texto, string Eol);

    private static List<Linha> Dividir(string s)
    {
        var linhas = new List<Linha>();
        var ini = 0;
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] != '\n') continue;
            var crlf = i > ini && s[i - 1] == '\r';
            linhas.Add(new Linha(s[ini..(crlf ? i - 1 : i)], crlf ? "\r\n" : "\n"));
            ini = i + 1;
        }
        if (ini < s.Length) linhas.Add(new Linha(s[ini..], ""));
        return linhas;
    }

    private static string Juntar(List<Linha> linhas)
    {
        var sb = new StringBuilder();
        foreach (var l in linhas) sb.Append(l.Texto).Append(l.Eol);
        return sb.ToString();
    }

    private bool EhInicio(string texto, out bool acrescentouQuebra)
    {
        acrescentouQuebra = texto == _marcas.Inicio + AvisoQuebra;
        return texto == _marcas.Inicio || acrescentouQuebra;
    }

    public bool TemBloco(string conteudo) =>
        Dividir(conteudo).Any(l => EhInicio(l.Texto, out _) || l.Texto == _marcas.Fim);

    /// <summary>Tira todo bloco do Foco (completo, órfão ou "fim" solto), sem tocar em mais nada.</summary>
    public string Remover(string conteudo)
    {
        var linhas = Dividir(conteudo);
        var saida = new List<Linha>(linhas.Count);
        for (var i = 0; i < linhas.Count; i++)
        {
            var t = linhas[i].Texto;
            if (t == _marcas.Fim) continue; // "fim" sem "início"
            if (!EhInicio(t, out var acrescentou)) { saida.Add(linhas[i]); continue; }

            var fim = -1;
            for (var j = i + 1; j < linhas.Count; j++) if (linhas[j].Texto == _marcas.Fim) { fim = j; break; }
            if (fim >= 0) i = fim;
            else // órfão: leva o cabeçalho e as linhas que o Foco gera, e para na primeira linha do usuário
            {
                while (i + 1 < linhas.Count && (LinhaDeEntrada.IsMatch(linhas[i + 1].Texto) || linhas[i + 1].Texto == Cabecalho)) i++;
            }
            // Uma linha posterior, acrescentada por outro programa, precisa desse separador.
            if (acrescentou && saida.Count > 0 && i == linhas.Count - 1)
                saida[^1] = saida[^1] with { Eol = "" };
        }
        return Juntar(saida);
    }

    /// <summary>Hosts bloqueados para uma lista de domínios (sem repetição, em ordem fixa; subdomínios comuns expandidos).</summary>
    public static IReadOnlyList<string> Hospedeiros(IEnumerable<string> dominios)
    {
        var todos = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var bruto in dominios)
        {
            var d = Dominios.Normalizar(bruto);
            if (d is null || Dns.DominiosEssenciais.ConflitaNormalizado(d)) continue;
            todos.Add(d);
            if (d.Count(c => c == '.') != 1) continue;
            foreach (var s in SubdominiosComuns)
            {
                var filho = $"{s}.{d}";
                if (!Dns.DominiosEssenciais.ConflitaNormalizado(filho)) todos.Add(filho);
            }
        }
        return [.. todos];
    }

    /// <summary>Devolve o conteúdo com o bloco no fim; qualquer bloco anterior é substituído. O que já existia fica intacto.</summary>
    public string Aplicar(string conteudo, IEnumerable<string> dominios)
    {
        var limpo = Remover(conteudo);
        var ultimaQuebra = Dividir(limpo).LastOrDefault(l => l.Eol.Length > 0).Eol;
        var eol = string.IsNullOrEmpty(ultimaQuebra) ? "\r\n" : ultimaQuebra;
        var precisaQuebra = limpo.Length > 0 && !limpo.EndsWith('\n');

        var sb = new StringBuilder(limpo);
        if (precisaQuebra) sb.Append(eol);
        sb.Append(_marcas.Inicio).Append(precisaQuebra ? AvisoQuebra : "").Append(eol);
        sb.Append(Cabecalho).Append(eol);
        foreach (var h in Hospedeiros(dominios))
            sb.Append("0.0.0.0 ").Append(h).Append(eol).Append(":: ").Append(h).Append(eol);
        sb.Append(_marcas.Fim).Append(eol);
        return sb.ToString();
    }
}

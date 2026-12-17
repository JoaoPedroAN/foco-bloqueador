using System.Text.RegularExpressions;

namespace Foco.Nucleo;

public enum TipoItem { Dominio, ProcessoWindows, PacoteAndroid, Categoria, ListaExterna, Redirecionamento }

/// <summary>Um item da lista, já normalizado. Crie com <see cref="Criar"/>.</summary>
public sealed partial record ItemLista(TipoItem Tipo, string Valor)
{
    [GeneratedRegex(@"^[a-z0-9 _\-.()]+\.exe$")] private static partial Regex NomeProcesso();
    [GeneratedRegex(@"^[a-z0-9][a-z0-9.\-]{0,49}_[a-z0-9]{13}$")] private static partial Regex PacoteStore();
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+$")] private static partial Regex NomePacote();
    [GeneratedRegex(@"^[a-z0-9][a-z0-9\-]{0,62}$")] private static partial Regex Identificador();

    /// <summary>Valor do item de redirecionamento: "de=>para" (ex.: "www.google.com=>forcesafesearch.google.com").</summary>
    public static string ValorRedirecionamento(string de, string para) => $"{de}=>{para}";

    /// <summary>Se o valor representa um app da Microsoft Store ("store:&lt;PackageFamilyName&gt;"), devolve o PackageFamilyName.</summary>
    public static string? ExtrairPacoteStore(string? valor) =>
        valor is not null && valor.StartsWith("store:", StringComparison.OrdinalIgnoreCase) && valor.Length > 6
            ? valor[6..]
            : null;

    /// <summary>Normaliza e valida. Devolve null se o texto não serve para o tipo.</summary>
    public static ItemLista? Criar(TipoItem tipo, string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        switch (tipo)
        {
            case TipoItem.Dominio:
                var d = Dominios.Normalizar(texto);
                return d is null ? null : new(tipo, d);
            case TipoItem.ProcessoWindows:
                var bruto = texto.Trim();
                if (bruto.StartsWith("store:", StringComparison.OrdinalIgnoreCase))
                {
                    var pfn = bruto[6..].Trim().ToLowerInvariant();
                    return pfn.Contains("..") || !PacoteStore().IsMatch(pfn) ? null : new(tipo, "store:" + pfn);
                }
                var nome = bruto[(bruto.LastIndexOfAny(['\\', '/']) + 1)..].Trim().ToLowerInvariant();
                if (nome.Length == 0) return null;
                if (!nome.Contains('.')) nome += ".exe"; // "telegram" ⇒ "telegram.exe"
                return NomeProcesso().IsMatch(nome) ? new(tipo, nome) : null;
            case TipoItem.Categoria:
            case TipoItem.ListaExterna:
                var id = texto.Trim().ToLowerInvariant();
                return Identificador().IsMatch(id) ? new(tipo, id) : null;
            case TipoItem.Redirecionamento:
                var partes = texto.Trim().ToLowerInvariant().Split("=>");
                if (partes.Length != 2) return null;
                var (de, para) = (partes[0].Trim(), partes[1].Trim());
                // Mantém o "www." de origem (é ele que se redireciona); só confere que são domínios válidos.
                return Dominios.Normalizar(de) is null || Dominios.Normalizar(para) is null || de.Contains(' ') || para.Contains(' ')
                    ? null : new(tipo, ValorRedirecionamento(de, para));
            default:
                var pacote = texto.Trim();
                return NomePacote().IsMatch(pacote) ? new(tipo, pacote) : null; // Android diferencia maiúsculas
        }
    }
}

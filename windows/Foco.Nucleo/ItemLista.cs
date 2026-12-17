using System.Text.RegularExpressions;

namespace Foco.Nucleo;

public enum TipoItem { Dominio, ProcessoWindows, PacoteAndroid }

/// <summary>Um item da lista, já normalizado. Crie com <see cref="Criar"/>.</summary>
public sealed partial record ItemLista(TipoItem Tipo, string Valor)
{
    [GeneratedRegex(@"^[a-z0-9 _\-.()]+\.exe$")] private static partial Regex NomeProcesso();
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+$")] private static partial Regex NomePacote();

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
                var nome = texto.Trim();
                nome = nome[(nome.LastIndexOfAny(['\\', '/']) + 1)..].Trim().ToLowerInvariant();
                if (nome.Length == 0) return null;
                if (!nome.Contains('.')) nome += ".exe"; // "telegram" ⇒ "telegram.exe"
                return NomeProcesso().IsMatch(nome) ? new(tipo, nome) : null;
            default:
                var pacote = texto.Trim();
                return NomePacote().IsMatch(pacote) ? new(tipo, pacote) : null; // Android diferencia maiúsculas
        }
    }
}

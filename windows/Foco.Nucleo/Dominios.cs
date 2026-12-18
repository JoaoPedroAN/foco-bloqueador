using System.Globalization;
using System.Text.RegularExpressions;

namespace Foco.Nucleo;

/// <summary>Normalização e validação de domínios digitados pelo usuário.</summary>
public static partial class Dominios
{
    [GeneratedRegex(@"^[a-z][a-z0-9+.\-]*://")] private static partial Regex Esquema();
    [GeneratedRegex(@"^[a-z0-9]([a-z0-9\-]{0,61}[a-z0-9])?$")] private static partial Regex Rotulo();
    [GeneratedRegex(@":\d{1,5}$")] private static partial Regex Porta();
    [GeneratedRegex(@"^([a-z]{2,63}|xn--[a-z0-9\-]{1,59})$")] private static partial Regex Tld();

    private static readonly IdnMapping Idn = new();

    /// <summary>
    /// "https://www.Instagram.com/" ⇒ "instagram.com". Tira esquema, usuário:senha, porta, caminho, "www.",
    /// "*." e pontos das pontas; converte acentos (IDN) para punycode. Devolve null para lixo, IP, "localhost" etc.
    /// </summary>
    public static string? Normalizar(string? entrada) =>
        NormalizarInterno(entrada, removerWww: true);

    public static string? NormalizarSemRemoverWww(string? entrada) =>
        NormalizarInterno(entrada, removerWww: false);

    private static string? NormalizarInterno(string? entrada, bool removerWww)
    {
        if (string.IsNullOrWhiteSpace(entrada)) return null;
        var s = entrada.Trim().ToLowerInvariant();
        s = Esquema().Replace(s, "");
        var fim = s.IndexOfAny(['/', '?', '#']);
        if (fim >= 0) s = s[..fim];
        var arroba = s.LastIndexOf('@');
        if (arroba >= 0) s = s[(arroba + 1)..];
        s = Porta().Replace(s, "");
        if (s.StartsWith("*.")) s = s[2..];
        s = s.Trim('.');
        if (removerWww && s.StartsWith("www.") && s.IndexOf('.', 4) > 0) s = s[4..];
        if (s.Length == 0 || s.Any(char.IsWhiteSpace)) return null;
        try { s = Idn.GetAscii(s); } catch (ArgumentException) { return null; }
        s = s.ToLowerInvariant();
        if (s.Length > 253) return null;
        var rotulos = s.Split('.');
        if (rotulos.Length < 2) return null;
        if (!rotulos.All(r => Rotulo().IsMatch(r))) return null;
        return Tld().IsMatch(rotulos[^1]) ? s : null;
    }
}

using System.Security.Cryptography;
using System.Text;

namespace Foco.Nucleo.Dns;

public sealed record ResultadoParseListaExterna(
    bool Valida,
    IReadOnlySet<string> Dominios,
    string Sha256,
    int LinhasValidas,
    int LinhasIgnoradasInvalidas,
    string? Erro);

/// <summary>
/// Parser e validador puro da lista pornô no formato hosts (StevenBlack/hosts extensão porn, licença MIT).
/// Nunca escreve no arquivo hosts do Windows: alimenta apenas o filtro DNS local em memória e exclui domínios essenciais.
/// </summary>
public static class ListaPornoStevenBlack
{
    public const string UrlPadrao = "https://raw.githubusercontent.com/StevenBlack/hosts/a32cbe1bc579091a6250b3907702669ad879bd1b/alternates/porn/hosts";

    public const string Sha256Padrao = "ce421d61af4600138cd0fb2218a1466f1ae2937d6e21d8f935f15ddc7c724682";

    private static readonly HashSet<string> NomesSistemaIgnorados = new(StringComparer.OrdinalIgnoreCase)
    {
        "localhost",
        "localhost.localdomain",
        "local",
        "broadcasthost",
        "0.0.0.0",
        "127.0.0.1",
        "255.255.255.255",
        "ip6-localhost",
        "ip6-loopback",
        "ip6-localnet",
        "ip6-mcastprefix",
        "ip6-allnodes",
        "ip6-allrouters",
        "ip6-allhosts",
    };

    public static string CalcularSha256(ReadOnlySpan<byte> dados) =>
        Convert.ToHexString(SHA256.HashData(dados)).ToLowerInvariant();

    public static ResultadoParseListaExterna Analisar(ReadOnlySpan<byte> dados, string? sha256Esperado = null)
    {
        if (dados.Length == 0)
            return new(false, new HashSet<string>(), "", 0, 0, "Lista externa vazia.");

        var sha256 = CalcularSha256(dados);
        if (!string.IsNullOrWhiteSpace(sha256Esperado))
        {
            var esperado = sha256Esperado.Trim().ToLowerInvariant();
            if (!string.Equals(sha256, esperado, StringComparison.Ordinal))
                return new(false, new HashSet<string>(), sha256, 0, 0, $"Falha na conferência SHA-256 da lista externa (esperado {esperado}, obtido {sha256}).");
        }

        if (dados.IndexOf((byte)0) >= 0)
            return new(false, new HashSet<string>(), sha256, 0, 0, "Lista externa contém bytes binários inválidos.");

        var texto = Encoding.UTF8.GetString(dados);
        var inicio = texto.TrimStart();
        if (inicio.StartsWith("<", StringComparison.Ordinal) || inicio.StartsWith("{", StringComparison.Ordinal))
            return new(false, new HashSet<string>(), sha256, 0, 0, "Formato inválido: esperado arquivo hosts, recebido HTML ou JSON.");

        var dominios = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var validas = 0;
        var invalidas = 0;

        using var leitor = new StringReader(texto);
        string? linha;
        while ((linha = leitor.ReadLine()) is not null)
        {
            var comentario = linha.IndexOf('#');
            if (comentario >= 0) linha = linha[..comentario];
            linha = linha.Trim();
            if (linha.Length == 0) continue;

            var partes = linha.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length < 2 || partes[0] is not ("0.0.0.0" or "127.0.0.1" or "::" or "::1"))
            {
                invalidas++;
                if (invalidas > 50 && validas == 0)
                    return new(false, new HashSet<string>(), sha256, validas, invalidas, "Formato hosts inválido: muitas linhas não reconhecidas.");
                continue;
            }

            var host = partes[1].Trim().TrimEnd('.').ToLowerInvariant();
            if (NomesSistemaIgnorados.Contains(host) || host.Contains('%'))
                continue;

            var normalizado = Dominios.NormalizarSemRemoverWww(host);
            if (normalizado is null)
            {
                invalidas++;
                continue;
            }

            validas++;
            if (!DominiosEssenciais.ConflitaNormalizado(normalizado))
                dominios.Add(normalizado);
        }

        if (dominios.Count == 0)
            return new(false, new HashSet<string>(), sha256, validas, invalidas, "Lista externa não contém nenhum domínio válido para bloqueio.");

        if (invalidas > validas)
            return new(false, new HashSet<string>(), sha256, validas, invalidas, "Formato hosts inconsistente: mais linhas inválidas que válidas.");

        return new(true, dominios, sha256, validas, invalidas, null);
    }
}

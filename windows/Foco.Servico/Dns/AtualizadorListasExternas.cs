using System.Text;
using System.Text.Json;
using Foco.Nucleo;
using Foco.Nucleo.Dns;

namespace Foco.Servico.Dns;

public sealed record ResultadoAtualizacaoLista(bool Sucesso, int Dominios, string? Sha256, string? Erro);

/// <summary>
/// Baixa/valida e armazena atomicamente a lista pornô externa (StevenBlack/hosts extensão porn, licença MIT)
/// na pasta de dados do serviço (NUNCA no hosts do Windows), com conferência SHA-256 e quarentena em corrupção.
/// </summary>
public sealed class AtualizadorListasExternas
{
    private const string NomeArquivoHosts = "stevenblack-porn.hosts";
    private const string NomeArquivoMeta = "stevenblack-porn.meta.json";
    private static readonly JsonSerializerOptions OpcoesJson = new() { WriteIndented = true };

    private readonly string _pastaListas;
    private readonly Func<CancellationToken, Task<byte[]>> _baixarPadrao;
    private readonly Action<string> _log;

    public AtualizadorListasExternas(
        string pastaListas,
        Func<CancellationToken, Task<byte[]>>? baixarPadrao = null,
        Action<string>? log = null)
    {
        _pastaListas = Path.GetFullPath(pastaListas);
        _baixarPadrao = baixarPadrao ?? BaixarViaHttpAsync;
        _log = log ?? (_ => { });
    }

    public string CaminhoHosts => Path.Combine(_pastaListas, NomeArquivoHosts);
    public string CaminhoMeta => Path.Combine(_pastaListas, NomeArquivoMeta);

    public async Task<ResultadoAtualizacaoLista> AtualizarAsync(
        string? sha256Esperado = null,
        string? origemLocalDev = null,
        CancellationToken ct = default)
    {
        byte[] dados;
        try
        {
            if (!string.IsNullOrWhiteSpace(origemLocalDev))
            {
                if (!Limites.EhBuildDev)
                    return new(false, 0, null, "Origem local de lista só é permitida no build DEV.");
                dados = origemLocalDev.StartsWith("http://127.0.0.1:", StringComparison.OrdinalIgnoreCase)
                    ? await BaixarUrlAsync(origemLocalDev, ct)
                    : await File.ReadAllBytesAsync(origemLocalDev, ct);
            }
            else
            {
                dados = await _baixarPadrao(ct);
            }
        }
        catch (Exception e)
        {
            return new(false, 0, null, $"Falha ao baixar lista externa: {e.Message}");
        }

        var analise = ListaPornoStevenBlack.Analisar(dados, sha256Esperado);
        if (!analise.Valida)
            return new(false, 0, analise.Sha256, analise.Erro ?? "Lista externa inválida.");

        Directory.CreateDirectory(_pastaListas);
        GravarAtomicoBytes(CaminhoHosts, dados);
        var meta = new MetaListaExterna(analise.Sha256, analise.Dominios.Count, DateTimeOffset.UtcNow);
        GravarAtomicoBytes(CaminhoMeta, new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(meta, OpcoesJson)));
        _log($"listas: stevenblack-porn atualizada ({analise.Dominios.Count} domínios, sha256={analise.Sha256[..12]}...).");
        return new(true, analise.Dominios.Count, analise.Sha256, null);
    }

    public IReadOnlySet<string> CarregarConjuntoAtual()
    {
        if (!File.Exists(CaminhoHosts))
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            string? shaEsperado = null;
            if (File.Exists(CaminhoMeta))
            {
                var meta = JsonSerializer.Deserialize<MetaListaExterna>(File.ReadAllText(CaminhoMeta, Encoding.UTF8));
                shaEsperado = meta?.Sha256;
            }
            var dados = File.ReadAllBytes(CaminhoHosts);
            var analise = ListaPornoStevenBlack.Analisar(dados, shaEsperado);
            if (!analise.Valida)
            {
                _log($"listas: arquivo {NomeArquivoHosts} inválido/adulterado ({analise.Erro}); movendo para .corrompido.");
                try { File.Move(CaminhoHosts, CaminhoHosts + ".corrompido", overwrite: true); } catch { }
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
            return analise.Dominios;
        }
        catch (Exception e)
        {
            _log($"listas: erro ao ler {NomeArquivoHosts} ({e.Message}); ignorando lista externa.");
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static Task<byte[]> BaixarViaHttpAsync(CancellationToken ct) =>
        BaixarUrlAsync(ListaPornoStevenBlack.UrlPadrao, ct);

    private static async Task<byte[]> BaixarUrlAsync(string url, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("FocoBloqueador/1.0");
        return await http.GetByteArrayAsync(url, ct);
    }

    private static void GravarAtomicoBytes(string caminho, byte[] bytes)
    {
        var tmp = caminho + ".foco.tmp";
        var criado = false;
        try
        {
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                criado = true;
                fs.Write(bytes);
                fs.Flush(true);
            }
            if (File.Exists(caminho)) File.Replace(tmp, caminho, null);
            else File.Move(tmp, caminho);
        }
        finally
        {
            if (criado && File.Exists(tmp)) try { File.Delete(tmp); } catch { }
        }
    }

    private sealed record MetaListaExterna(string Sha256, int Dominios, DateTimeOffset AtualizadaEmUtc);
}

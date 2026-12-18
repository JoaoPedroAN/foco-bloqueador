using Foco.Nucleo.Dns;

namespace Foco.Servico.Dns;

public sealed record ResultadoAtualizacaoLista(bool Sucesso, int Dominios, string? Sha256, string? Erro);

/// <summary>Baixa a revisão publicada da lista StevenBlack e valida seu SHA-256 antes da promoção atômica.</summary>
public sealed class AtualizadorListasExternas
{
    private const string NomeArquivoHosts = "stevenblack-porn.hosts";
    private const int MaximoBytesLista = 10 * 1024 * 1024;
    private readonly string _pastaListas;
    private readonly Func<CancellationToken, Task<byte[]>> _baixar;
    private readonly string _sha256Esperado;
    private readonly Action<string> _log;

    public AtualizadorListasExternas(
        string pastaListas,
        Func<CancellationToken, Task<byte[]>>? baixarPadrao = null,
        Action<string>? log = null,
        string? sha256Esperado = null)
    {
        _pastaListas = Path.GetFullPath(pastaListas);
        _baixar = baixarPadrao ?? BaixarViaHttpAsync;
        _sha256Esperado = sha256Esperado ?? ListaPornoStevenBlack.Sha256Padrao;
        _log = log ?? (_ => { });
    }

    public string CaminhoHosts => Path.Combine(_pastaListas, NomeArquivoHosts);
    internal sealed record ListaPreparada(ResultadoAtualizacaoLista Resultado, byte[]? Bytes);

    public async Task<ResultadoAtualizacaoLista> AtualizarAsync(CancellationToken ct = default)
    {
        var preparada = await PrepararAsync(ct);
        return Publicar(preparada);
    }

    internal async Task<ListaPreparada> PrepararAsync(CancellationToken ct = default)
    {
        try
        {
            var dados = await _baixar(ct);
            var analise = Analisar(dados);
            if (!analise.Valida)
                return new(new(false, 0, null, analise.Erro ?? "Lista externa inválida."), null);

            return new(new(true, analise.Dominios.Count, analise.Sha256, null), dados);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return new(new(false, 0, null, $"Falha ao baixar lista externa: {e.Message}"), null);
        }
    }

    internal ResultadoAtualizacaoLista Publicar(ListaPreparada preparada)
    {
        if (preparada.Bytes is null) return preparada.Resultado;

        Directory.CreateDirectory(_pastaListas);
        GravarAtomicoBytes(CaminhoHosts, preparada.Bytes);
        var r = preparada.Resultado;
        _log($"listas: stevenblack-porn atualizada ({r.Dominios} domínios, SHA-256 conferido).");
        return r;
    }

    public IReadOnlySet<string> CarregarConjuntoAtual()
    {
        if (!File.Exists(CaminhoHosts))
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var arquivo = new FileStream(CaminhoHosts, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (arquivo.Length > MaximoBytesLista)
                throw new InvalidDataException("A lista externa excede o tamanho aceito.");
            var dados = new byte[arquivo.Length];
            arquivo.ReadExactly(dados);
            var analise = Analisar(dados);
            if (analise.Valida) return analise.Dominios;

            _log($"listas: {NomeArquivoHosts} inválido ({analise.Erro}).");
            File.Move(CaminhoHosts, CaminhoHosts + ".corrompido", overwrite: true);
        }
        catch (Exception e)
        {
            _log($"listas: erro ao ler {NomeArquivoHosts} ({e.Message}).");
        }
        return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    private ResultadoParseListaExterna Analisar(byte[] dados)
    {
        if (dados.Length > MaximoBytesLista)
            throw new InvalidDataException("A lista externa excede o tamanho aceito.");
        return ListaPornoStevenBlack.Analisar(dados, _sha256Esperado);
    }

    private static async Task<byte[]> BaixarViaHttpAsync(CancellationToken ct)
    {
        using var prazo = CancellationTokenSource.CreateLinkedTokenSource(ct);
        prazo.CancelAfter(TimeSpan.FromSeconds(25));
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        http.DefaultRequestHeaders.UserAgent.ParseAdd("FocoBloqueador/1.0");
        using var resposta = await http.GetAsync(
            ListaPornoStevenBlack.UrlPadrao, HttpCompletionOption.ResponseHeadersRead, prazo.Token);
        resposta.EnsureSuccessStatusCode();
        if (resposta.Content.Headers.ContentLength > MaximoBytesLista)
            throw new InvalidDataException("A lista externa excede o tamanho aceito.");

        using var origem = await resposta.Content.ReadAsStreamAsync(prazo.Token);
        using var destino = new MemoryStream();
        var bloco = new byte[8192];
        int lidos;
        while ((lidos = await origem.ReadAsync(bloco, prazo.Token)) != 0)
        {
            if (destino.Length + lidos > MaximoBytesLista)
                throw new InvalidDataException("A lista externa excede o tamanho aceito.");
            destino.Write(bloco, 0, lidos);
        }
        return destino.ToArray();
    }

    private static void GravarAtomicoBytes(string caminho, byte[] bytes)
    {
        var temporario = caminho + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var fs = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes);
                fs.Flush(true);
            }
            File.Move(temporario, caminho, overwrite: true);
        }
        finally
        {
            File.Delete(temporario);
        }
    }
}

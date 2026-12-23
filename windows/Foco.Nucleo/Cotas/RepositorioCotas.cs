using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Foco.Nucleo.Cotas;

public sealed class CotasCorrompidasException(string mensagem, Exception? interna = null)
    : Exception(mensagem, interna);

/// <summary>
/// Persistência atômica de cotas.json com Camada 3 de defesa em profundidade:
/// recusa gravar regras de pornografia/SafeSearch, saneia regras proibidas na leitura e falha fechado (fail-closed) se corrompido.
/// </summary>
public sealed class RepositorioCotas
{
    public static readonly JsonSerializerOptions OpcoesJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _caminho;
    private readonly Action? _antesDaTroca;

    public RepositorioCotas(string caminho, Action? antesDaTroca = null) =>
        (_caminho, _antesDaTroca) = (caminho, antesDaTroca);

    public string Caminho => _caminho;

    public RegistroCotas? Carregar(
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPornoExternos = null,
        Action<string>? log = null)
    {
        if (!File.Exists(_caminho)) return null;
        try
        {
            var json = File.ReadAllText(_caminho);
            var bruto = JsonSerializer.Deserialize<RegistroCotas>(json, OpcoesJson)
                ?? throw new CotasCorrompidasException("cotas.json vazio.");
            ValidarEstrutura(bruto);
            return MotorCotas.Sanear(bruto, lista, dominiosPornoExternos, log);
        }
        catch (CotasCorrompidasException) { throw; }
        catch (JsonException e)
        {
            throw new CotasCorrompidasException("cotas.json ilegível.", e);
        }
    }

    public void Salvar(
        RegistroCotas registro,
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPornoExternos = null)
    {
        ValidarEstrutura(registro);
        foreach (var r in registro.Regras)
        {
            if (ClassificadorPornografia.EhAlvoProibidoParaCota(r.Tipo, r.Alvo, lista, dominiosPornoExternos))
                throw new InvalidOperationException($"Recusado gravar cota para alvo proibido: {r.Chave}.");
        }
        var bytes = JsonSerializer.SerializeToUtf8Bytes(registro, OpcoesJson);
        GravacaoAtomica.Salvar(_caminho, bytes, _antesDaTroca);
    }

    private static void ValidarEstrutura(RegistroCotas r)
    {
        if (r.Versao != LimitesCota.VersaoAtual)
            throw new CotasCorrompidasException($"Versão de cotas.json não suportada: {r.Versao}.");
        if (r.Regras is null || r.Dia is null)
            throw new CotasCorrompidasException("cotas.json sem campos obrigatórios.");
        if (!DateOnly.TryParseExact(r.Dia.DataLocal, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new CotasCorrompidasException("dataLocal inválida em cotas.json.");
        if (r.Dia.ProximoResetMinimoUtc == default || r.Dia.UltimaHoraUtc == default)
            throw new CotasCorrompidasException("Datas ausentes em cotas.json.");
    }
}

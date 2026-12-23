using System.Text.Json;
using System.Text.Json.Serialization;

namespace Foco.Nucleo.Cotas;

public enum TipoAlvoCota
{
    Grupo,
    Dominio,
    Processo,
    Pacote,
}

public static class TipoAlvoCotaExtensoes
{
    public static string ParaTexto(this TipoAlvoCota tipo) => tipo switch
    {
        TipoAlvoCota.Grupo => "grupo",
        TipoAlvoCota.Dominio => "dominio",
        TipoAlvoCota.Processo => "processo",
        TipoAlvoCota.Pacote => "pacote",
        _ => throw new ArgumentOutOfRangeException(nameof(tipo), tipo, "Tipo de alvo de cota inválido."),
    };

    public static bool TentarLer(string? texto, out TipoAlvoCota tipo)
    {
        switch (texto?.Trim().ToLowerInvariant())
        {
            case "grupo":
                tipo = TipoAlvoCota.Grupo;
                return true;
            case "dominio":
                tipo = TipoAlvoCota.Dominio;
                return true;
            case "processo":
                tipo = TipoAlvoCota.Processo;
                return true;
            case "pacote":
                tipo = TipoAlvoCota.Pacote;
                return true;
            default:
                tipo = default;
                return false;
        }
    }
}

public sealed class TipoAlvoCotaJsonConverter : JsonConverter<TipoAlvoCota>
{
    public override TipoAlvoCota Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String || !TipoAlvoCotaExtensoes.TentarLer(reader.GetString(), out var tipo))
            throw new JsonException("Tipo de alvo de cota inválido.");
        return tipo;
    }

    public override void Write(Utf8JsonWriter writer, TipoAlvoCota value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ParaTexto());
}

public static class LimitesCota
{
    public const int VersaoAtual = 1;
    public const int MinimoMinutos = 1;
    public const int MaximoMinutos = 180;
    public const int MaximoRegras = 64;
    public const int PenalidadeReinicioOfflineSegundos = 10;
    public const int IntervaloCheckpointSegundos = 10;
}

public sealed record RegraCota(
    [property: JsonConverter(typeof(TipoAlvoCotaJsonConverter))] TipoAlvoCota Tipo,
    string Alvo,
    int MinutosDiarios)
{
    [JsonIgnore]
    public string Chave => ChaveDe(Tipo, Alvo);

    [JsonIgnore]
    public int LimiteSegundos => MinutosDiarios * 60;

    public static string ChaveDe(TipoAlvoCota tipo, string alvo) => $"{tipo.ParaTexto()}:{alvo}";
}

public sealed record CotaAtiva(
    string Chave,
    DateTimeOffset IniciadoEmUtc,
    DateTimeOffset UltimoCheckpointUtc);

public sealed record EstadoDiaCotas(
    string DataLocal,
    DateTimeOffset ProximoResetMinimoUtc,
    DateTimeOffset UltimaHoraUtc,
    bool SemRedeNoDia,
    Dictionary<string, int> ConsumidoSegundos,
    List<CotaAtiva> Ativos);

public sealed record RegistroCotas(
    int Versao,
    List<RegraCota> Regras,
    EstadoDiaCotas Dia,
    MarcaDeTempo? Marca = null);

public sealed record ResultadoOperacaoCota(
    bool Ok,
    RegistroCotas Estado,
    string? CodigoErro = null,
    string? Mensagem = null);

public sealed record ResultadoAvancoCotas(
    RegistroCotas Estado,
    bool MudouEstado,
    bool AlgumaExpirou,
    bool PrecisaCheckpoint);

public sealed record ResumoItemCota(
    [property: JsonConverter(typeof(TipoAlvoCotaJsonConverter))] TipoAlvoCota Tipo,
    string Alvo,
    string Chave,
    string NomeExibicao,
    int MinutosDiarios,
    int ConsumidoSegundos,
    int RestanteSegundos,
    bool EmUso,
    bool Esgotada);

public sealed record ResumoCotas(
    string DataLocal,
    DateTimeOffset ProximoResetMinimoUtc,
    bool BloqueioAtivo,
    bool PodeCriarOuAumentar,
    IReadOnlyList<ResumoItemCota> Itens);

/// <summary>
/// Exceções temporárias ativas concedidas por cotas em uso.
/// Defesa em profundidade (Camada 4): recusa SEMPRE qualquer domínio/app de pornografia ou SafeSearch.
/// </summary>
public sealed class ExcecoesCotaAtivas
{
    public static readonly ExcecoesCotaAtivas Vazia = new(
        new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        new HashSet<string>(StringComparer.Ordinal));

    public IReadOnlySet<string> Dominios { get; }
    public IReadOnlySet<string> Processos { get; }
    public IReadOnlySet<string> Pacotes { get; }

    public bool EstaVazia => Dominios.Count == 0 && Processos.Count == 0 && Pacotes.Count == 0;

    public ExcecoesCotaAtivas(
        IReadOnlySet<string> dominios,
        IReadOnlySet<string> processos,
        IReadOnlySet<string> pacotes)
    {
        Dominios = dominios;
        Processos = processos;
        Pacotes = pacotes;
    }

    public bool PermiteDominio(string? host, IReadOnlySet<string>? dominiosPornoExternos = null)
    {
        if (Dominios.Count == 0 || string.IsNullOrWhiteSpace(host)) return false;
        if (ClassificadorPornografia.EhDominioPornografia(host, dominiosPornoExternos)
            || ClassificadorPornografia.EhDominioProtegidoSafeSearch(host))
            return false;

        var h = Nucleo.Dominios.Normalizar(host);
        if (h is null) return false;
        while (true)
        {
            if (Dominios.Contains(h)) return true;
            var ponto = h.IndexOf('.');
            if (ponto < 0) return false;
            h = h[(ponto + 1)..];
        }
    }

    public bool PermiteProcesso(string? nomeOuStore)
    {
        if (Processos.Count == 0 || string.IsNullOrWhiteSpace(nomeOuStore)) return false;
        if (ClassificadorPornografia.EhAppPornografia(nomeOuStore)) return false;
        var norm = ItemLista.Criar(TipoItem.ProcessoWindows, nomeOuStore)?.Valor;
        return norm is not null && Processos.Contains(norm);
    }

    public bool PermitePacote(string? pacote)
    {
        if (Pacotes.Count == 0 || string.IsNullOrWhiteSpace(pacote)) return false;
        if (ClassificadorPornografia.EhAppPornografia(pacote)) return false;
        var norm = ItemLista.Criar(TipoItem.PacoteAndroid, pacote)?.Valor;
        return norm is not null && Pacotes.Contains(norm);
    }

    public bool Equivalente(ExcecoesCotaAtivas? outra)
    {
        if (outra is null) return EstaVazia;
        if (ReferenceEquals(this, outra)) return true;
        return Dominios.Count == outra.Dominios.Count
            && Processos.Count == outra.Processos.Count
            && Pacotes.Count == outra.Pacotes.Count
            && Dominios.SetEquals(outra.Dominios)
            && Processos.SetEquals(outra.Processos)
            && Pacotes.SetEquals(outra.Pacotes);
    }
}

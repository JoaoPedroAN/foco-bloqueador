using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Foco.Nucleo;

public enum NavegadorPolitica
{
    Chrome,
    Edge,
    Brave,
    Firefox
}

public enum TipoValorRegistro
{
    String,
    ExpandString,
    DWord,
    QWord,
    MultiString,
    Binary,
    Outro
}

public sealed record ValorRegistroPolitica(TipoValorRegistro Tipo, object? Valor);

public sealed record AlvoRegistroPolitica(
    NavegadorPolitica Navegador,
    string CaminhoChaveBase,
    string NomeValorDoH,
    string ValorDoH,
    string SubchaveBloqueio);

public sealed record PlanoListaRegistro(
    IReadOnlyDictionary<string, string> DefinirValores,
    IReadOnlyList<string> RemoverNomes,
    IReadOnlyDictionary<string, string> NovoMapaFoco);

public sealed record ManifestoFirefoxArquivo(
    bool ArquivoExistiaAntes,
    bool DistributionCriadaPeloFoco,
    bool PoliciesCriadoPeloFoco,
    bool WebsiteFilterCriadoPeloFoco,
    bool BlockCriadoPeloFoco,
    bool DnsExistiaAntes,
    string? DnsOriginalJson,
    IReadOnlyList<string> PadroesAdicionados,
    string? OriginalTextoBase64,
    string? UltimoTextoGravadoSha256);

public sealed record ResultadoPoliciesJson(string NovoJson, ManifestoFirefoxArquivo Manifesto, bool Alterou);

public sealed record ResultadoReversaoPoliciesJson(bool RemoverArquivo, string? NovoJson);

public sealed class PoliticaExternaInvalidaException(string mensagem) : Exception(mensagem);

/// <summary>
/// Monta e desmonta configurações de políticas oficiais dos navegadores (W04), de forma pura:
/// - Chrome, Edge e Brave: DnsOverHttpsMode="off" e URLBlocklist numerada em HKLM\SOFTWARE\Policies\...
/// - Firefox: policies.json (DNSOverHTTPS + WebsiteFilter.Block) e, se houver chave prévia no Registro, o equivalente em HKLM.
/// Preserva políticas preexistentes e alterações externas sem enfraquecer restrições existentes.
/// </summary>
public static class MontadorPoliticas
{
    public const int LimitePadroesFirefox = 1000;
    public const string CaminhoRegistroFirefox = @"SOFTWARE\Policies\Mozilla\Firefox";

    private static readonly JsonSerializerOptions OpcoesJson = new() { WriteIndented = true };

    public static IReadOnlyList<AlvoRegistroPolitica> AlvosChromium { get; } =
    [
        new(NavegadorPolitica.Chrome, @"SOFTWARE\Policies\Google\Chrome", "DnsOverHttpsMode", "off", "URLBlocklist"),
        new(NavegadorPolitica.Edge, @"SOFTWARE\Policies\Microsoft\Edge", "DnsOverHttpsMode", "off", "URLBlocklist"),
        new(NavegadorPolitica.Brave, @"SOFTWARE\Policies\BraveSoftware\Brave", "DnsOverHttpsMode", "off", "URLBlocklist"),
    ];

    /// <summary>Domínios normalizados e ordenados para URLBlocklist do Chromium (um domínio cobre seus subdomínios).</summary>
    public static IReadOnlyList<string> RegrasUrlChromium(IEnumerable<string> dominios)
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var bruto in dominios)
        {
            var n = Dominios.Normalizar(bruto);
            if (n is not null) set.Add(n);
        }
        return [.. set];
    }

    /// <summary>Match patterns oficiais do WebsiteFilter do Firefox (*://*.dominio/* cobre ápice e subdomínios), limitados a 1000.</summary>
    public static IReadOnlyList<string> PadroesFirefox(IEnumerable<string> dominios) =>
        RegrasUrlChromium(dominios)
            .Take(LimitePadroesFirefox)
            .Select(d => $"*://*.{d}/*")
            .ToArray();

    private static string LerPadraoWebsiteFilter(JsonNode? item) =>
        item is JsonValue valor && valor.TryGetValue<string>(out var texto) && texto is not null
            ? texto
            : throw new PoliticaExternaInvalidaException("Elemento de 'WebsiteFilter.Block' de policies.json não é texto.");

    /// <summary>
    /// Planeja atualizações em uma subchave de lista numerada ("1", "2", ...) preservando entradas preexistentes
    /// ou modificadas externamente e alocando apenas índices inteiros positivos livres.
    /// </summary>
    public static PlanoListaRegistro PlanejarAplicacaoLista(
        IReadOnlyDictionary<string, ValorRegistroPolitica> existentes,
        IReadOnlyDictionary<string, string> ownedByFoco,
        IReadOnlyList<string> regrasDesejadas)
    {
        var desejadasSet = new HashSet<string>(regrasDesejadas, StringComparer.OrdinalIgnoreCase);
        var novoMapaFoco = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var valoresTerceiros = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var nomesOcupados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var definir = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var remover = new List<string>();

        foreach (var (nome, atual) in existentes)
        {
            var texto = atual.Valor as string;
            if (ownedByFoco.TryGetValue(nome, out var valorFoco))
            {
                var intacto = atual.Tipo == TipoValorRegistro.String && string.Equals(texto, valorFoco, StringComparison.Ordinal);
                if (!intacto)
                {
                    // Alterado externamente: Foco cede a posse desse slot para não sobrescrever alteração externa.
                    nomesOcupados.Add(nome);
                    if (texto is not null) valoresTerceiros.Add(texto);
                    continue;
                }

                if (desejadasSet.Contains(valorFoco) && !novoMapaFoco.Values.Contains(valorFoco, StringComparer.OrdinalIgnoreCase))
                {
                    novoMapaFoco[nome] = valorFoco;
                    nomesOcupados.Add(nome);
                }
                else
                {
                    remover.Add(nome);
                }
            }
            else
            {
                nomesOcupados.Add(nome);
                if (atual.Tipo == TipoValorRegistro.String && texto is not null)
                    valoresTerceiros.Add(texto);
            }
        }

        var indice = 1;
        foreach (var regra in regrasDesejadas)
        {
            if (valoresTerceiros.Contains(regra) || novoMapaFoco.Values.Contains(regra, StringComparer.OrdinalIgnoreCase))
                continue;

            while (nomesOcupados.Contains(indice.ToString())) indice++;
            var slot = indice.ToString();
            nomesOcupados.Add(slot);
            definir[slot] = regra;
            novoMapaFoco[slot] = regra;
            indice++;
        }

        return new PlanoListaRegistro(definir, remover, novoMapaFoco);
    }

    /// <summary>Planeja remoção apenas dos slots que pertencem ao Foco e ainda possuem exatamente o valor gravado por ele.</summary>
    public static IReadOnlyList<string> PlanejarReversaoLista(
        IReadOnlyDictionary<string, ValorRegistroPolitica> existentes,
        IReadOnlyDictionary<string, string> ownedByFoco)
    {
        var remover = new List<string>();
        foreach (var (nome, valorFoco) in ownedByFoco)
        {
            if (existentes.TryGetValue(nome, out var atual)
                && atual.Tipo == TipoValorRegistro.String
                && string.Equals(atual.Valor as string, valorFoco, StringComparison.Ordinal))
            {
                remover.Add(nome);
            }
        }
        return remover;
    }

    public static ResultadoPoliciesJson AplicarEmPoliciesJson(
        string? jsonAtual,
        ManifestoFirefoxArquivo? manifestoAnterior,
        IReadOnlyList<string> padroesDesejados)
    {
        JsonObject root;
        if (jsonAtual is null)
        {
            root = new JsonObject();
        }
        else
        {
            try
            {
                root = JsonNode.Parse(jsonAtual) as JsonObject
                    ?? throw new PoliticaExternaInvalidaException("policies.json não contém um objeto JSON raiz.");
            }
            catch (JsonException e)
            {
                throw new PoliticaExternaInvalidaException($"policies.json inválido: {e.Message}");
            }
        }

        var arquivoExistia = manifestoAnterior?.ArquivoExistiaAntes ?? (jsonAtual is not null);
        var originalBase64 = manifestoAnterior?.OriginalTextoBase64
            ?? (jsonAtual is not null ? Convert.ToBase64String(Encoding.UTF8.GetBytes(jsonAtual)) : null);

        JsonObject policiesObj;
        bool policiesCriado;
        if (!root.TryGetPropertyValue("policies", out var polNode) || polNode is null)
        {
            policiesObj = new JsonObject();
            root["policies"] = policiesObj;
            policiesCriado = manifestoAnterior?.PoliciesCriadoPeloFoco ?? true;
        }
        else if (polNode is JsonObject po)
        {
            policiesObj = po;
            policiesCriado = manifestoAnterior?.PoliciesCriadoPeloFoco ?? false;
        }
        else
        {
            throw new PoliticaExternaInvalidaException("Campo 'policies' de policies.json não é um objeto.");
        }

        bool dnsExistiaAntes;
        string? dnsOriginalJson;
        if (manifestoAnterior is not null)
        {
            dnsExistiaAntes = manifestoAnterior.DnsExistiaAntes;
            dnsOriginalJson = manifestoAnterior.DnsOriginalJson;
        }
        else if (policiesObj.TryGetPropertyValue("DNSOverHTTPS", out var dnsAtual) && dnsAtual is not null)
        {
            dnsExistiaAntes = true;
            dnsOriginalJson = dnsAtual.ToJsonString();
        }
        else
        {
            dnsExistiaAntes = false;
            dnsOriginalJson = null;
        }

        policiesObj["DNSOverHTTPS"] = new JsonObject
        {
            ["Enabled"] = false,
            ["Locked"] = true
        };

        JsonObject wfObj;
        bool wfCriado;
        if (!policiesObj.TryGetPropertyValue("WebsiteFilter", out var wfNode) || wfNode is null)
        {
            wfObj = new JsonObject();
            policiesObj["WebsiteFilter"] = wfObj;
            wfCriado = manifestoAnterior?.WebsiteFilterCriadoPeloFoco ?? true;
        }
        else if (wfNode is JsonObject existingWf)
        {
            wfObj = existingWf;
            wfCriado = manifestoAnterior?.WebsiteFilterCriadoPeloFoco ?? false;
        }
        else
        {
            throw new PoliticaExternaInvalidaException("Campo 'WebsiteFilter' de policies.json não é um objeto.");
        }

        JsonArray blockArr;
        bool blockCriado;
        if (!wfObj.TryGetPropertyValue("Block", out var blockNode) || blockNode is null)
        {
            blockArr = new JsonArray();
            wfObj["Block"] = blockArr;
            blockCriado = manifestoAnterior?.BlockCriadoPeloFoco ?? true;
        }
        else if (blockNode is JsonArray existingArr)
        {
            blockArr = existingArr;
            blockCriado = manifestoAnterior?.BlockCriadoPeloFoco ?? false;
        }
        else
        {
            throw new PoliticaExternaInvalidaException("Campo 'WebsiteFilter.Block' de policies.json não é um array.");
        }

        var anterioresFoco = new HashSet<string>(manifestoAnterior?.PadroesAdicionados ?? [], StringComparer.OrdinalIgnoreCase);
        var desejadosSet = new HashSet<string>(padroesDesejados, StringComparer.OrdinalIgnoreCase);
        var mantidos = new List<string>();
        var atuaisTerceiros = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var novosFoco = new List<string>();

        foreach (var item in blockArr)
        {
            var texto = LerPadraoWebsiteFilter(item);
            if (anterioresFoco.Contains(texto))
            {
                if (desejadosSet.Contains(texto) && !novosFoco.Contains(texto, StringComparer.OrdinalIgnoreCase))
                {
                    mantidos.Add(texto);
                    novosFoco.Add(texto);
                }
            }
            else
            {
                mantidos.Add(texto);
                atuaisTerceiros.Add(texto);
            }
        }

        foreach (var p in padroesDesejados)
        {
            if (mantidos.Count >= LimitePadroesFirefox) break;
            if (atuaisTerceiros.Contains(p) || novosFoco.Contains(p, StringComparer.OrdinalIgnoreCase)) continue;
            mantidos.Add(p);
            novosFoco.Add(p);
        }

        blockArr.Clear();
        foreach (var m in mantidos) blockArr.Add(m);

        var novoJson = root.ToJsonString(OpcoesJson);
        var novoSha = Sha256Texto(novoJson);
        var alterou = jsonAtual is null || !string.Equals(Sha256Texto(jsonAtual), novoSha, StringComparison.Ordinal);

        var manifesto = new ManifestoFirefoxArquivo(
            arquivoExistia,
            manifestoAnterior?.DistributionCriadaPeloFoco ?? false,
            policiesCriado,
            wfCriado,
            blockCriado,
            dnsExistiaAntes,
            dnsOriginalJson,
            novosFoco,
            originalBase64,
            novoSha);

        return new ResultadoPoliciesJson(novoJson, manifesto, alterou);
    }

    public static ResultadoReversaoPoliciesJson ReverterDePoliciesJson(string jsonAtual, ManifestoFirefoxArquivo manifesto)
    {
        if (manifesto.ArquivoExistiaAntes
            && manifesto.OriginalTextoBase64 is not null
            && manifesto.UltimoTextoGravadoSha256 is not null
            && string.Equals(Sha256Texto(jsonAtual), manifesto.UltimoTextoGravadoSha256, StringComparison.Ordinal))
        {
            var original = Encoding.UTF8.GetString(Convert.FromBase64String(manifesto.OriginalTextoBase64));
            return new ResultadoReversaoPoliciesJson(false, original);
        }

        JsonObject root;
        try
        {
            root = JsonNode.Parse(jsonAtual) as JsonObject
                ?? throw new PoliticaExternaInvalidaException("policies.json não contém um objeto JSON raiz.");
        }
        catch (JsonException e)
        {
            throw new PoliticaExternaInvalidaException($"policies.json inválido ao reverter: {e.Message}");
        }

        if (root.TryGetPropertyValue("policies", out var polNode) && polNode is JsonObject pol)
        {
            if (pol.TryGetPropertyValue("WebsiteFilter", out var wfNode) && wfNode is JsonObject wf)
            {
                if (wf.TryGetPropertyValue("Block", out var blockNode) && blockNode is JsonArray blockArr)
                {
                    var remover = new HashSet<string>(manifesto.PadroesAdicionados, StringComparer.OrdinalIgnoreCase);
                    var restantes = blockArr.Select(LerPadraoWebsiteFilter).Where(s => !remover.Contains(s)).ToList();
                    blockArr.Clear();
                    foreach (var r in restantes) blockArr.Add(r);

                    if (blockArr.Count == 0 && manifesto.BlockCriadoPeloFoco)
                        wf.Remove("Block");
                }

                if (wf.Count == 0 && manifesto.WebsiteFilterCriadoPeloFoco)
                    pol.Remove("WebsiteFilter");
            }

            if (pol.TryGetPropertyValue("DNSOverHTTPS", out var dnsNode) && dnsNode is JsonObject dnsObj
                && dnsObj.Count == 2
                && dnsObj["Enabled"] is JsonValue ev && ev.TryGetValue<bool>(out var en) && !en
                && dnsObj["Locked"] is JsonValue lv && lv.TryGetValue<bool>(out var lk) && lk)
            {
                if (manifesto.DnsExistiaAntes && manifesto.DnsOriginalJson is not null)
                    pol["DNSOverHTTPS"] = JsonNode.Parse(manifesto.DnsOriginalJson);
                else
                    pol.Remove("DNSOverHTTPS");
            }

            if (pol.Count == 0 && manifesto.PoliciesCriadoPeloFoco)
                root.Remove("policies");
        }

        if (root.Count == 0 && !manifesto.ArquivoExistiaAntes)
            return new ResultadoReversaoPoliciesJson(true, null);

        return new ResultadoReversaoPoliciesJson(false, root.ToJsonString(OpcoesJson));
    }

    public static string Sha256Texto(string texto) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));
}

using System.Text.Encodings.Web;
using System.Text.Json;

namespace Foco.Nucleo;

/// <summary>Redirecionamento de domínio (busca segura: www.google.com ⇒ forcesafesearch.google.com).</summary>
public sealed record Redirecionamento(string De, string Para);

/// <summary>Um grupo da lista (Instagram, YouTube...) que o usuário liga ou desliga de uma vez.</summary>
public sealed record GrupoBloqueio
{
    public string Id { get; init; } = "";
    public string Nome { get; init; } = "";
    public bool Ativo { get; init; } = true;
    public IReadOnlyList<string> Dominios { get; init; } = [];
    public IReadOnlyList<string> ProcessosWindows { get; init; } = [];
    public IReadOnlyList<string> PacotesAndroid { get; init; } = [];
    /// <summary>Categorias mantidas por terceiros (ex.: "pornografia", via DNS Cloudflare for Families; usado no W09).</summary>
    public IReadOnlyList<string> Categorias { get; init; } = [];
    /// <summary>Listas externas baixadas fora da sessão (ex.: "stevenblack-porn"; usado no W09).</summary>
    public IReadOnlyList<string> ListasExternas { get; init; } = [];
    public IReadOnlyList<Redirecionamento> Redirecionamentos { get; init; } = [];
}

/// <summary>
/// A lista de bloqueios: grupos com domínios, processos do Windows e pacotes do Android.
/// Imutável: toda alteração devolve uma lista nova. Domínio bloqueia também os subdomínios.
/// </summary>
public sealed class ListaBloqueio
{
    public const string IdPersonalizados = "personalizados";

    private static readonly JsonSerializerOptions Opcoes = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public int Versao { get; init; } = 1;
    public IReadOnlyList<GrupoBloqueio> Grupos { get; init; } = [];

    private readonly Lazy<IReadOnlySet<ItemLista>> _ativos;
    public ListaBloqueio() => _ativos = new(CalcularAtivos);

    public static ListaBloqueio DeJson(string json) =>
        JsonSerializer.Deserialize<ListaBloqueio>(json, Opcoes) ?? new ListaBloqueio();

    public string ParaJson() => JsonSerializer.Serialize(this, Opcoes);

    private IReadOnlySet<ItemLista> CalcularAtivos()
    {
        var itens = new HashSet<ItemLista>();
        foreach (var g in Grupos.Where(g => g.Ativo))
        {
            foreach (var d in g.Dominios)
                if (!Dns.DominiosEssenciais.Conflita(d)) itens.Add(new(TipoItem.Dominio, d));
            foreach (var p in g.ProcessosWindows) itens.Add(new(TipoItem.ProcessoWindows, p));
            foreach (var p in g.PacotesAndroid) itens.Add(new(TipoItem.PacoteAndroid, p));
            // Proteções que não são domínio/processo/pacote (categoria de DNS, lista externa, busca segura):
            // também contam como "ativas" para a trava de remoção (revisão W02 r1).
            foreach (var c in g.Categorias) itens.Add(new(TipoItem.Categoria, c));
            foreach (var l in g.ListasExternas) itens.Add(new(TipoItem.ListaExterna, l));
            foreach (var r in g.Redirecionamentos)
                if (!Dns.DominiosEssenciais.DesviaEssencial(r.De, r.Para))
                    itens.Add(new(TipoItem.Redirecionamento, ItemLista.ValorRedirecionamento(r.De, r.Para)));
        }
        return itens;
    }

    /// <summary>Tudo o que está bloqueando agora (só grupos ligados).</summary>
    public IReadOnlySet<ItemLista> ItensAtivos() => _ativos.Value;

    /// <summary>O host (ou um domínio acima dele) está bloqueado? "www.instagram.com" casa com "instagram.com"; "notinstagram.com" não.</summary>
    public bool Bloqueia(string? host)
    {
        var h = Dominios.Normalizar(host);
        if (h is null) return false;
        while (true)
        {
            if (_ativos.Value.Contains(new ItemLista(TipoItem.Dominio, h))) return true;
            var ponto = h.IndexOf('.');
            if (ponto < 0) return false;
            h = h[(ponto + 1)..];
        }
    }

    public bool BloqueiaProcesso(string? nome) =>
        ItemLista.Criar(TipoItem.ProcessoWindows, nome) is { } i && _ativos.Value.Contains(i);

    public bool BloqueiaPacoteStore(string? pacoteFamilyName) =>
        !string.IsNullOrWhiteSpace(pacoteFamilyName)
        && ItemLista.Criar(TipoItem.ProcessoWindows, "store:" + pacoteFamilyName.Trim()) is { } i
        && _ativos.Value.Contains(i);

    public bool BloqueiaPacote(string? pacote) =>
        ItemLista.Criar(TipoItem.PacoteAndroid, pacote) is { } i && _ativos.Value.Contains(i);

    /// <summary>Problemas encontrados (lista vazia = válida): ids repetidos, itens não normalizados ou inválidos.</summary>
    public IReadOnlyList<string> Validar()
    {
        var erros = new List<string>();
        foreach (var rep in Grupos.GroupBy(g => g.Id).Where(x => x.Count() > 1)) erros.Add($"Grupo repetido: '{rep.Key}'.");
        foreach (var g in Grupos)
        {
            if (string.IsNullOrWhiteSpace(g.Id)) erros.Add("Grupo sem id.");
            foreach (var d in g.Dominios) if (Dominios.Normalizar(d) != d) erros.Add($"Domínio inválido: '{d}'.");
            foreach (var p in g.ProcessosWindows) if (ItemLista.Criar(TipoItem.ProcessoWindows, p)?.Valor != p) erros.Add($"Processo inválido: '{p}'.");
            foreach (var p in g.PacotesAndroid) if (ItemLista.Criar(TipoItem.PacoteAndroid, p)?.Valor != p) erros.Add($"Pacote inválido: '{p}'.");
            foreach (var c in g.Categorias) if (ItemLista.Criar(TipoItem.Categoria, c)?.Valor != c) erros.Add($"Categoria inválida: '{c}'.");
            foreach (var l in g.ListasExternas) if (ItemLista.Criar(TipoItem.ListaExterna, l)?.Valor != l) erros.Add($"Lista externa inválida: '{l}'.");
            foreach (var r in g.Redirecionamentos)
            {
                var v = ItemLista.ValorRedirecionamento(r.De, r.Para);
                if (ItemLista.Criar(TipoItem.Redirecionamento, v)?.Valor != v) erros.Add($"Redirecionamento inválido: '{r.De}' ⇒ '{r.Para}'.");
            }
            foreach (var dup in g.Redirecionamentos.GroupBy(r => r.De.Trim().ToLowerInvariant()).Where(x => x.Count() > 1))
                erros.Add($"Redirecionamento duplicado para '{dup.Key}'.");
        }
        foreach (var dupAtivo in Grupos.Where(g => g.Ativo)
                     .SelectMany(g => g.Redirecionamentos)
                     .GroupBy(r => r.De.Trim().ToLowerInvariant())
                     .Where(x => x.Count() > 1))
        {
            var msg = $"Redirecionamento duplicado para '{dupAtivo.Key}'.";
            if (!erros.Contains(msg)) erros.Add(msg);
        }
        return erros;
    }

    /// <summary>Devolve uma lista com o item a mais, no grupo "personalizados" (criado se não existir e ligado).</summary>
    public ListaBloqueio ComItem(ItemLista item)
    {
        if (_ativos.Value.Contains(item)) return this;
        var grupos = Grupos.ToList();
        var idx = grupos.FindIndex(g => g.Id == IdPersonalizados);
        var g0 = idx >= 0 ? grupos[idx] : new GrupoBloqueio { Id = IdPersonalizados, Nome = "Adicionados por mim", Ativo = true };
        var g1 = item.Tipo switch
        {
            TipoItem.Dominio => g0 with { Dominios = [.. g0.Dominios.Where(x => x != item.Valor), item.Valor] },
            TipoItem.ProcessoWindows => g0 with { ProcessosWindows = [.. g0.ProcessosWindows.Where(x => x != item.Valor), item.Valor] },
            TipoItem.PacoteAndroid => g0 with { PacotesAndroid = [.. g0.PacotesAndroid.Where(x => x != item.Valor), item.Valor] },
            TipoItem.Categoria => g0 with { Categorias = [.. g0.Categorias.Where(x => x != item.Valor), item.Valor] },
            TipoItem.ListaExterna => g0 with { ListasExternas = [.. g0.ListasExternas.Where(x => x != item.Valor), item.Valor] },
            _ => g0 with { Redirecionamentos = [.. g0.Redirecionamentos.Where(r => ItemLista.ValorRedirecionamento(r.De, r.Para) != item.Valor), ParaRedirecionamento(item.Valor)] },
        };
        g1 = g1 with { Ativo = true }; // adicionar liga: o item precisa valer na hora
        if (idx >= 0) grupos[idx] = g1; else grupos.Add(g1);
        return new ListaBloqueio { Versao = Versao, Grupos = grupos };
    }

    private static Redirecionamento ParaRedirecionamento(string valor)
    {
        var p = valor.Split("=>");
        return new Redirecionamento(p[0], p[1]);
    }

    /// <summary>Lista sem esse domínio em nenhum grupo (usado pela interface ao remover; o serviço decide se pode).</summary>
    public ListaBloqueio SemDominio(string dominio) => new()
    {
        Versao = Versao,
        Grupos = [.. Grupos.Select(g => g with { Dominios = [.. g.Dominios.Where(d => d != dominio)] })],
    };

    /// <summary>Lista sem esse processo/app em nenhum grupo (usado pela interface ao remover; o serviço decide se pode).</summary>
    public ListaBloqueio SemProcesso(string processo) => new()
    {
        Versao = Versao,
        Grupos = [.. Grupos.Select(g => g with { ProcessosWindows = [.. g.ProcessosWindows.Where(p => p != processo)] })],
    };

    /// <summary>Lista com o grupo ligado ou desligado.</summary>
    public ListaBloqueio ComGrupoAtivo(string id, bool ativo) => new()
    {
        Versao = Versao,
        Grupos = [.. Grupos.Select(g => g.Id == id ? g with { Ativo = ativo } : g)],
    };
}

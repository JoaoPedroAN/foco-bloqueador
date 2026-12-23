using Foco.Nucleo.Cotas;

namespace Foco.Nucleo.Dns;

public enum AcaoFiltroDns
{
    Bloquear,
    RedirecionarBuscaSegura,
    RepassarUpstream,
}

public sealed record DecisaoFiltroDns(
    AcaoFiltroDns Acao,
    string? DestinoRedirecionamento = null,
    bool ModoFamilia = true);

/// <summary>
/// Domínios essenciais protegidos na edição, nas pontes, no hosts e no DNS (PLANO §5, Q2, Q3),
/// mesmo que apareçam em listas externas ou adições acidentais.
/// Apenas "www.google.com" pode sofrer redirecionamento SafeSearch para "forcesafesearch.google.com".
/// </summary>
public static class DominiosEssenciais
{
    private static readonly string[] RaizesSubdominioProtegidas =
    [
        "drive.google.com",
        "docs.google.com",
        "drive.usercontent.google.com",
        "drive.googleapis.com",
        "docs.googleapis.com",
        "googleusercontent.com",
        "accounts.google.com",
        "mail.google.com",
        "gmail.com",
        "whatsapp.com",
        "pubmed.ncbi.nlm.nih.gov",
    ];

    private static readonly HashSet<string> DominiosExatosProtegidos = new(StringComparer.OrdinalIgnoreCase)
    {
        "google.com",
        "www.google.com",
        "workspace.google.com",
        "www.googleapis.com",
        "forcesafesearch.google.com",
        "strict.bing.com",
    };

    // Uma regra por sufixo também alcança os serviços filhos. Calcular uma vez
    // (a lista externa contém centenas de milhares de nomes).
    private static readonly HashSet<string> Ancestrais = RaizesSubdominioProtegidas.Concat(DominiosExatosProtegidos)
        .SelectMany(d => d.Select((c, i) => c == '.' ? d[(i + 1)..] : null).OfType<string>())
        .ToHashSet(StringComparer.Ordinal);

    public static bool Conflita(string dominio) =>
        Dominios.NormalizarSemRemoverWww(dominio) is { } h && ConflitaNormalizado(h);

    internal static bool ConflitaNormalizado(string host) =>
        Ancestrais.Contains(host) || EssencialNormalizado(host);

    public static bool DesviaEssencial(string origem, string destino)
    {
        var host = Dominios.NormalizarSemRemoverWww(origem);
        return host != null && ConflitaNormalizado(host) && !(host == "www.google.com" &&
            Dominios.NormalizarSemRemoverWww(destino) == "forcesafesearch.google.com");
    }

    public static bool EhEssencial(string? host) =>
        Dominios.NormalizarSemRemoverWww(host) is { } h && EssencialNormalizado(h);

    private static bool EssencialNormalizado(string h)
    {
        if (DominiosExatosProtegidos.Contains(h)) return true;
        foreach (var raiz in RaizesSubdominioProtegidas)
        {
            if (string.Equals(h, raiz, StringComparison.Ordinal) || h.EndsWith("." + raiz, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}

/// <summary>
/// Regras puras do filtro DNS local (W09):
/// 1) Redirecionamentos de busca segura (ex.: www.google.com -> forcesafesearch.google.com, www.bing.com -> strict.bing.com),
///    com resolução segura de conflito (só destinos permitidos; prefere lista padrão ou mais antigo).
/// 2) Proteção incondicional de domínios essenciais.
/// 3) Bloqueio da lista ativa (incluindo subdomínios e R3) e da lista pornô local (quando ligada).
/// 4) Categoria pornografia via Cloudflare for Families (1.1.1.3 / 1.0.0.3).
/// </summary>
public sealed class RegrasFiltroDns
{
    public const string IdCategoriaPornografia = "pornografia";
    public const string IdListaPornoStevenBlack = "stevenblack-porn";

    private static readonly HashSet<string> DestinosBuscaSeguraPermitidos = new(StringComparer.OrdinalIgnoreCase)
    {
        "forcesafesearch.google.com",
        "strict.bing.com",
        "safe.duckduckgo.com",
        "restrict.youtube.com",
        "restrictmoderate.youtube.com",
    };

    private readonly ListaBloqueio _lista;
    private readonly IReadOnlySet<string> _dominiosPorno;
    private readonly Dictionary<string, string> _redirecionamentos;
    private readonly ExcecoesCotaAtivas _excecoesCota;

    public bool UsarCategoriaPornografia { get; }
    public bool UsarListaPornoLocal { get; }

    public RegrasFiltroDns(
        ListaBloqueio listaAtiva,
        IReadOnlySet<string>? dominiosPornoLocal,
        ListaBloqueio? listaPadrao = null,
        ExcecoesCotaAtivas? excecoesCota = null)
    {
        _lista = listaAtiva;
        _dominiosPorno = dominiosPornoLocal ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _excecoesCota = excecoesCota ?? ExcecoesCotaAtivas.Vazia;

        var ativos = listaAtiva.ItensAtivos();
        UsarCategoriaPornografia = ativos.Contains(new ItemLista(TipoItem.Categoria, IdCategoriaPornografia));
        UsarListaPornoLocal = ativos.Contains(new ItemLista(TipoItem.ListaExterna, IdListaPornoStevenBlack));
        _redirecionamentos = ResolverRedirecionamentos(listaAtiva, listaPadrao);
    }

    private static Dictionary<string, string> ResolverRedirecionamentos(ListaBloqueio listaAtiva, ListaBloqueio? listaPadrao)
    {
        var padraoPorOrigem = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (listaPadrao is not null)
        {
            foreach (var g in listaPadrao.Grupos.Where(g => g.Ativo))
                foreach (var r in g.Redirecionamentos)
                {
                    var de = NormalizarOrigem(r.De);
                    var para = NormalizarDestinoSeguro(r.Para);
                    if (de is not null && para is not null && !padraoPorOrigem.ContainsKey(de))
                        padraoPorOrigem[de] = para;
                }
        }

        var mapa = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in listaAtiva.Grupos.Where(g => g.Ativo))
        {
            foreach (var r in g.Redirecionamentos)
            {
                var de = NormalizarOrigem(r.De);
                var para = NormalizarDestinoSeguro(r.Para);
                if (de is null || para is null || DominiosEssenciais.DesviaEssencial(de, para)) continue;

                // Se a lista padrão define um destino para este 'de' e ele também está ativo na lista atual,
                // ou se já há um registro mais antigo, mantém o da lista padrão / mais antigo.
                if (mapa.ContainsKey(de))
                {
                    if (padraoPorOrigem.TryGetValue(de, out var alvoPadrao) && string.Equals(para, alvoPadrao, StringComparison.Ordinal))
                        mapa[de] = para;
                    continue;
                }
                mapa[de] = para;
            }
        }
        return mapa;
    }

    private static string? NormalizarOrigem(string? de) =>
        Dominios.NormalizarSemRemoverWww(de);

    private static string? NormalizarDestinoSeguro(string? para)
    {
        var p = Dominios.NormalizarSemRemoverWww(para);
        return p is not null && DestinosBuscaSeguraPermitidos.Contains(p) ? p : null;
    }

    public DecisaoFiltroDns Decidir(string? dominio)
    {
        var hostExato = Dominios.NormalizarSemRemoverWww(dominio);
        if (hostExato is null)
            return new DecisaoFiltroDns(AcaoFiltroDns.RepassarUpstream, null, UsarCategoriaPornografia);

        // 1) SafeSearch sempre ativo, nunca contornado por cota
        if (_redirecionamentos.TryGetValue(hostExato, out var destino))
            return new DecisaoFiltroDns(AcaoFiltroDns.RedirecionarBuscaSegura, destino, UsarCategoriaPornografia);

        // 2) Domínios essenciais de estudo/comunicação
        if (DominiosEssenciais.ConflitaNormalizado(hostExato))
            return new DecisaoFiltroDns(AcaoFiltroDns.RepassarUpstream, null, UsarCategoriaPornografia);

        // 3) PORNOGRAFIA ANTES DE QUALQUER COTA (Camada 4 + Emenda 1: apenas EhDominioPornografia, nunca SafeSearch)
        if (UsarListaPornoLocal && ContemComSubdominio(_dominiosPorno, hostExato))
            return new DecisaoFiltroDns(AcaoFiltroDns.Bloquear, null, UsarCategoriaPornografia);

        if ((UsarCategoriaPornografia || UsarListaPornoLocal)
            && ClassificadorPornografia.EhDominioPornografia(hostExato))
            return new DecisaoFiltroDns(AcaoFiltroDns.Bloquear, null, UsarCategoriaPornografia);

        // 4) Lista ativa (respeitando cota ativa não-pornografia, mantendo ModoFamilia 1.1.1.3 inviolável)
        if (_lista.Bloqueia(hostExato))
        {
            if (_excecoesCota.PermiteDominio(hostExato, _dominiosPorno))
                return new DecisaoFiltroDns(AcaoFiltroDns.RepassarUpstream, null, UsarCategoriaPornografia);
            return new DecisaoFiltroDns(AcaoFiltroDns.Bloquear, null, UsarCategoriaPornografia);
        }

        // 5) Padrão: repasse upstream mantendo ModoFamilia (1.1.1.3) sempre soberano
        return new DecisaoFiltroDns(AcaoFiltroDns.RepassarUpstream, null, UsarCategoriaPornografia);
    }

    private static bool ContemComSubdominio(IReadOnlySet<string> conjunto, string host)
    {
        if (conjunto.Count == 0) return false;
        var h = host;
        while (true)
        {
            if (conjunto.Contains(h) && !DominiosEssenciais.ConflitaNormalizado(h)) return true;
            var ponto = h.IndexOf('.');
            if (ponto < 0) return false;
            h = h[(ponto + 1)..];
        }
    }
}

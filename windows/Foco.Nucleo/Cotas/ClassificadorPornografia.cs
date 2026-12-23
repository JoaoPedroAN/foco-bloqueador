using System.Globalization;
using System.Text;
using Foco.Nucleo.Dns;

namespace Foco.Nucleo.Cotas;

/// <summary>
/// Defesa em profundidade (Camada 0): classificação canônica de pornografia e domínios protegidos de SafeSearch.
/// Regra inviolável (Emenda 1):
/// - <see cref="EhDominioPornografia"/> identifica APENAS pornografia explícita (usado para hard-block em DNS/hosts/extensão).
/// - <see cref="EhDominioProtegidoSafeSearch"/> identifica buscadores/destinos SafeSearch (NUNCA hard-block em DNS, mas proibidos para cota).
/// - <see cref="EhAlvoPornografiaOuSafeSearch"/> e <see cref="EhAlvoProibidoParaCota"/> rejeitam AMBOS para qualquer cota diária.
/// </summary>
public static class ClassificadorPornografia
{
    private static readonly HashSet<string> DominiosSafeSearch = new(StringComparer.OrdinalIgnoreCase)
    {
        "google.com",
        "www.google.com",
        "bing.com",
        "www.bing.com",
        "forcesafesearch.google.com",
        "strict.bing.com",
        "safe.duckduckgo.com",
        "restrict.youtube.com",
        "restrictmoderate.youtube.com",
    };

    private static readonly HashSet<string> TldsAdultos = new(StringComparer.OrdinalIgnoreCase)
    {
        "xxx", "porn", "sex", "adult", "sexy", "webcam", "cam",
    };

    private static readonly HashSet<string> DominiosAdultosConhecidos = new(StringComparer.OrdinalIgnoreCase)
    {
        "pornhub.com", "xvideos.com", "xnxx.com", "xhamster.com", "redtube.com", "youporn.com",
        "tube8.com", "spankbang.com", "eporner.com", "brazzers.com", "chaturbate.com", "stripchat.com",
        "bongacams.com", "livejasmin.com", "cam4.com", "myfreecams.com", "onlyfans.com", "fansly.com",
        "rule34.xxx", "rule34.paheal.net", "nhentai.net", "hanime.tv", "e-hentai.org", "exhentai.org",
        "gelbooru.com", "danbooru.donmai.us", "erome.com", "motherless.com", "tnaflix.com", "beeg.com",
        "txxx.com", "hqporner.com", "missav.com", "missav.ws", "youjizz.com", "drtuber.com",
        "nuvid.com", "sunporno.com", "fapello.com", "coomer.su", "coomer.party", "kemono.su",
        "simpcity.su", "sex.com", "xvids.com", "porntrex.com", "sxyprn.com", "javhd.com",
    };

    private static readonly string[] SubstringsAdultasInequivocas =
    [
        "porn", "xvideo", "xnxx", "xhamster", "hentai", "nsfw", "onlyfans", "chaturbate",
        "brazzers", "redtube", "youporn", "spankbang", "rule34", "stripchat", "livejasmin",
        "bongacams", "erome", "fapello", "camgirl", "javhd", "missav", "youjizz", "xvids", "txxx",
    ];

    private static readonly HashSet<string> RotulosExatosAdultos = new(StringComparer.OrdinalIgnoreCase)
    {
        "xxx", "sex", "sexo", "sexy", "adult", "adulto", "putaria", "nudes", "cam4",
    };

    private static readonly string[] TokensGrupoSubstrings =
    [
        "porn", "porno", "pornografia", "adult", "adulto", "xxx", "nsfw", "hentai", "erotic", "erotico",
    ];

    private static readonly HashSet<string> TokensGrupoExatos = new(StringComparer.OrdinalIgnoreCase)
    {
        "sex", "sexo", "sexy", "putaria", "nudes",
    };

    private static readonly string[] SubstringsAppAdultas =
    [
        "porn", "xvideo", "xnxx", "xhamster", "hentai", "nsfw", "onlyfans",
        "chaturbate", "brazzers", "redtube", "youporn", "rule34", "stripchat", "erome",
    ];

    private static readonly HashSet<string> SegmentosAppAdultos = new(StringComparer.OrdinalIgnoreCase)
    {
        "xxx", "sex", "sexo", "sexy", "adult", "adulto", "putaria", "nudes",
    };

    private static readonly HashSet<string> PacotesEssenciaisAndroid = new(StringComparer.OrdinalIgnoreCase)
    {
        "br.foco.bloqueador",
        "br.foco.bloqueador.dev",
        "com.android.settings",
        "com.android.systemui",
        "com.android.phone",
        "com.android.dialer",
        "com.samsung.android.dialer",
        "com.google.android.dialer",
        "com.android.emergency",
        "com.android.packageinstaller",
        "com.google.android.packageinstaller",
    };

    /// <summary>
    /// Identifica origens e destinos de SafeSearch (Google, Bing, DuckDuckGo Safe, YouTube Restricted).
    /// Proibidos para cota, mas NUNCA tratados como hard-block de pornografia no DNS.
    /// </summary>
    public static bool EhDominioProtegidoSafeSearch(string? dominio)
    {
        var exato = Dominios.NormalizarSemRemoverWww(dominio);
        if (exato is null) return false;
        if (DominiosSafeSearch.Contains(exato)) return true;
        var semWww = Dominios.Normalizar(dominio);
        return semWww is not null && DominiosSafeSearch.Contains(semWww);
    }

    /// <summary>
    /// Identifica APENAS domínios de pornografia explícita (lista externa StevenBlack, TLDs adultos,
    /// domínios conhecidos e tokens adultos inequívocos). Nunca retorna true para Google/Bing/SafeSearch
    /// nem para domínios essenciais de estudo.
    /// </summary>
    public static bool EhDominioPornografia(string? dominio, IReadOnlySet<string>? dominiosPornoExternos = null)
    {
        var exato = Dominios.NormalizarSemRemoverWww(dominio);
        if (exato is null) return false;
        if (EhDominioProtegidoSafeSearch(exato) || DominiosEssenciais.EhEssencial(exato))
            return false;

        if (dominiosPornoExternos is { Count: > 0 } && ContemComSubdominio(dominiosPornoExternos, exato))
            return true;

        var semWww = Dominios.Normalizar(exato) ?? exato;
        if (dominiosPornoExternos is { Count: > 0 } && semWww != exato && ContemComSubdominio(dominiosPornoExternos, semWww))
            return true;

        if (ContemComSubdominio(DominiosAdultosConhecidos, semWww))
            return true;

        var rotulos = semWww.Split('.');
        if (rotulos.Length < 2) return false;

        if (TldsAdultos.Contains(rotulos[^1]))
            return true;

        for (var i = 0; i < rotulos.Length - 1; i++)
        {
            var r = rotulos[i];
            if (RotulosExatosAdultos.Contains(r))
                return true;
            foreach (var sub in SubstringsAdultasInequivocas)
            {
                if (r.Contains(sub, StringComparison.Ordinal))
                    return true;
            }
            if (r.Contains('-'))
            {
                foreach (var parte in r.Split('-', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (RotulosExatosAdultos.Contains(parte))
                        return true;
                }
            }
        }

        return false;
    }

    public static bool EhTextoGrupoPornografia(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return false;
        var limpo = RemoverAcentos(texto).ToLowerInvariant();
        foreach (var sub in TokensGrupoSubstrings)
        {
            if (limpo.Contains(sub, StringComparison.Ordinal))
                return true;
        }
        var partes = limpo.Split([' ', '-', '_', '.', '/', ':', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
        return partes.Any(p => TokensGrupoExatos.Contains(p));
    }

    /// <summary>
    /// Retorna true para o grupo "pornografia" e qualquer grupo que carregue proteção adulta,
    /// categorias, listas externas ou redirecionamentos SafeSearch.
    /// </summary>
    public static bool EhGrupoPornografia(GrupoBloqueio? grupo)
    {
        if (grupo is null) return false;
        if (EhTextoGrupoPornografia(grupo.Id) || EhTextoGrupoPornografia(grupo.Nome))
            return true;
        if (grupo.Categorias.Count > 0 || grupo.ListasExternas.Count > 0 || grupo.Redirecionamentos.Count > 0)
            return true;
        return false;
    }

    public static bool EhAppPornografia(string? appOuPacote)
    {
        if (string.IsNullOrWhiteSpace(appOuPacote)) return false;
        var limpo = RemoverAcentos(appOuPacote.Trim()).ToLowerInvariant();
        if (limpo.StartsWith("store:", StringComparison.Ordinal))
            limpo = limpo[6..];
        if (limpo.EndsWith(".exe", StringComparison.Ordinal))
            limpo = limpo[..^4];

        foreach (var sub in SubstringsAppAdultas)
        {
            if (limpo.Contains(sub, StringComparison.Ordinal))
                return true;
        }

        var segmentos = limpo.Split(['.', '_', '-', ' ', '/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        return segmentos.Any(s => SegmentosAppAdultos.Contains(s));
    }

    /// <summary>
    /// Retorna true se o alvo for bloqueado especificamente por regra inviolável de pornografia ou SafeSearch
    /// (gera erro "pornografia_proibida").
    /// </summary>
    public static bool EhAlvoPornografiaOuSafeSearch(
        TipoAlvoCota tipo,
        string? alvoBruto,
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPornoExternos = null)
    {
        if (string.IsNullOrWhiteSpace(alvoBruto)) return false;
        switch (tipo)
        {
            case TipoAlvoCota.Grupo:
                var id = alvoBruto.Trim().ToLowerInvariant();
                if (EhTextoGrupoPornografia(id)) return true;
                var grupo = lista.Grupos.FirstOrDefault(g => string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase));
                if (grupo is null) return false;
                if (EhGrupoPornografia(grupo)) return true;
                if (grupo.Dominios.Any(d => EhDominioPornografia(d, dominiosPornoExternos) || EhDominioProtegidoSafeSearch(d)))
                    return true;
                if (grupo.ProcessosWindows.Any(EhAppPornografia) || grupo.PacotesAndroid.Any(EhAppPornografia))
                    return true;
                return false;

            case TipoAlvoCota.Dominio:
                if (EhDominioProtegidoSafeSearch(alvoBruto) || EhDominioPornografia(alvoBruto, dominiosPornoExternos))
                    return true;
                var dNorm = Dominios.Normalizar(alvoBruto);
                if (dNorm is null) return false;
                if (PertenceAGrupoPornografia(lista, TipoItem.Dominio, dNorm))
                    return true;
                var acompanhantes = ServicosRelacionados.ExpandirDominiosFamilia(dNorm);
                return acompanhantes.Any(d => EhDominioPornografia(d, dominiosPornoExternos) || EhDominioProtegidoSafeSearch(d));

            case TipoAlvoCota.Processo:
                if (EhAppPornografia(alvoBruto)) return true;
                var procNorm = ItemLista.Criar(TipoItem.ProcessoWindows, alvoBruto)?.Valor;
                return procNorm is not null && PertenceAGrupoPornografia(lista, TipoItem.ProcessoWindows, procNorm);

            case TipoAlvoCota.Pacote:
                if (EhAppPornografia(alvoBruto)) return true;
                var pkgNorm = ItemLista.Criar(TipoItem.PacoteAndroid, alvoBruto)?.Valor;
                return pkgNorm is not null && PertenceAGrupoPornografia(lista, TipoItem.PacoteAndroid, pkgNorm);

            default:
                return true;
        }
    }

    public static bool EhAlvoProtegidoOuEssencial(TipoAlvoCota tipo, string? alvoBruto)
    {
        if (string.IsNullOrWhiteSpace(alvoBruto)) return false;
        switch (tipo)
        {
            case TipoAlvoCota.Dominio:
                var d = Dominios.Normalizar(alvoBruto);
                return d is not null && DominiosEssenciais.Conflita(d);
            case TipoAlvoCota.Processo:
                var proc = ItemLista.Criar(TipoItem.ProcessoWindows, alvoBruto)?.Valor;
                return proc is not null && ProcessosProtegidos.EhProtegidoNaLista(proc);
            case TipoAlvoCota.Pacote:
                var pkg = ItemLista.Criar(TipoItem.PacoteAndroid, alvoBruto)?.Valor;
                return pkg is not null && PacotesEssenciaisAndroid.Contains(pkg);
            default:
                return false;
        }
    }

    /// <summary>
    /// Verificação completa para saber se um alvo pode receber cota diária.
    /// Rejeita pornografia, SafeSearch, grupos ausentes/proibidos e serviços/processos protegidos.
    /// </summary>
    public static bool EhAlvoProibidoParaCota(
        TipoAlvoCota tipo,
        string? alvoBruto,
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPornoExternos = null)
    {
        if (string.IsNullOrWhiteSpace(alvoBruto)) return true;
        if (EhAlvoPornografiaOuSafeSearch(tipo, alvoBruto, lista, dominiosPornoExternos))
            return true;
        if (EhAlvoProtegidoOuEssencial(tipo, alvoBruto))
            return true;
        if (tipo == TipoAlvoCota.Grupo)
        {
            var id = alvoBruto.Trim().ToLowerInvariant();
            var grupo = lista.Grupos.FirstOrDefault(g => string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase));
            return grupo is null;
        }
        return false;
    }

    private static bool PertenceAGrupoPornografia(ListaBloqueio lista, TipoItem tipo, string valorNormalizado)
    {
        static bool CasaDominioOuSubdominio(string candidato, string? alvoGrupo)
        {
            var dNorm = Dominios.Normalizar(alvoGrupo);
            if (dNorm is null) return false;
            return string.Equals(candidato, dNorm, StringComparison.OrdinalIgnoreCase)
                || candidato.EndsWith("." + dNorm, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var g in lista.Grupos)
        {
            if (!EhGrupoPornografia(g)) continue;
            var contem = tipo switch
            {
                TipoItem.Dominio => g.Dominios.Any(d => CasaDominioOuSubdominio(valorNormalizado, d))
                    || g.Redirecionamentos.Any(r =>
                        CasaDominioOuSubdominio(valorNormalizado, r.De)
                        || CasaDominioOuSubdominio(valorNormalizado, r.Para)),
                TipoItem.ProcessoWindows => g.ProcessosWindows.Any(p => string.Equals(p, valorNormalizado, StringComparison.OrdinalIgnoreCase)),
                TipoItem.PacoteAndroid => g.PacotesAndroid.Any(p => string.Equals(p, valorNormalizado, StringComparison.Ordinal)),
                _ => false,
            };
            if (contem) return true;
        }
        return false;
    }

    private static bool ContemComSubdominio(IReadOnlySet<string> conjunto, string host)
    {
        var h = host;
        while (true)
        {
            if (conjunto.Contains(h)) return true;
            var ponto = h.IndexOf('.');
            if (ponto < 0) return false;
            h = h[(ponto + 1)..];
        }
    }

    private static string RemoverAcentos(string texto)
    {
        var normalizado = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalizado.Length);
        foreach (var ch in normalizado)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}

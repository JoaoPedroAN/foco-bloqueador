namespace Foco.Nucleo.Cotas;

/// <summary>
/// Tabela canônica compartilhada (paridade C# / Kotlin) que acopla apps, domínios e CDNs da mesma família
/// para que uma cota em um app/site libere seus domínios acompanhantes e para impedir empilhamento de cotas.
/// </summary>
public static class ServicosRelacionados
{
    public sealed record FamiliaServico(
        string Id,
        IReadOnlyList<string> Dominios,
        IReadOnlyList<string> ProcessosWindows,
        IReadOnlyList<string> PacotesAndroid);

    public sealed record ExpansaoAlvo(
        HashSet<string> Dominios,
        HashSet<string> Processos,
        HashSet<string> Pacotes)
    {
        public bool Sobrepoe(ExpansaoAlvo outra) =>
            Processos.Overlaps(outra.Processos)
            || Pacotes.Overlaps(outra.Pacotes)
            || DominiosSobrepoem(Dominios, outra.Dominios);

        private static bool DominiosSobrepoem(HashSet<string> a, HashSet<string> b)
        {
            if (a.Count == 0 || b.Count == 0) return false;
            foreach (var da in a)
            {
                foreach (var db in b)
                {
                    if (string.Equals(da, db, StringComparison.OrdinalIgnoreCase)
                        || da.EndsWith("." + db, StringComparison.OrdinalIgnoreCase)
                        || db.EndsWith("." + da, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }
    }

    public static IReadOnlyList<FamiliaServico> Familias { get; } =
    [
        new("instagram",
            ["instagram.com", "cdninstagram.com", "threads.net", "threads.com"],
            [],
            ["com.instagram.android", "com.instagram.lite", "com.instagram.barcelona"]),
        new("youtube",
            ["youtube.com", "youtu.be", "youtube-nocookie.com", "googlevideo.com", "ytimg.com", "youtubekids.com"],
            [],
            ["com.google.android.youtube", "com.google.android.apps.youtube.music", "com.google.android.apps.youtube.kids", "app.revanced.android.youtube"]),
        new("facebook",
            ["facebook.com", "fb.com", "fbcdn.net", "messenger.com"],
            [],
            ["com.facebook.katana", "com.facebook.lite", "com.facebook.orca"]),
        new("tiktok",
            ["tiktok.com", "tiktokcdn.com", "tiktokv.com"],
            [],
            ["com.zhiliaoapp.musically", "com.ss.android.ugc.trill"]),
        new("x",
            ["x.com", "twitter.com", "twimg.com"],
            [],
            ["com.twitter.android"]),
        new("reddit",
            ["reddit.com", "redd.it", "redditmedia.com"],
            [],
            ["com.reddit.frontpage"]),
        new("telegram",
            ["telegram.org", "t.me", "telegram.me"],
            ["telegram.exe"],
            ["org.telegram.messenger", "org.telegram.messenger.web", "org.thunderdog.challegram"]),
        new("pinterest",
            ["pinterest.com"],
            [],
            ["com.pinterest"]),
        new("kwai",
            ["kwai.com"],
            [],
            ["com.kwai.video"]),
        new("snapchat",
            ["snapchat.com"],
            [],
            ["com.snapchat.android"]),
        new("twitch",
            ["twitch.tv"],
            [],
            ["tv.twitch.android.app"]),
    ];

    public static FamiliaServico? FamiliaPorDominio(string? dominio)
    {
        var h = Dominios.Normalizar(dominio);
        if (h is null) return null;
        foreach (var f in Familias)
        {
            if (f.Dominios.Any(d => h == d || h.EndsWith("." + d, StringComparison.Ordinal)))
                return f;
        }
        return null;
    }

    public static FamiliaServico? FamiliaPorProcesso(string? processo)
    {
        var p = ItemLista.Criar(TipoItem.ProcessoWindows, processo)?.Valor;
        if (p is null) return null;
        return Familias.FirstOrDefault(f => f.ProcessosWindows.Any(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase)));
    }

    public static FamiliaServico? FamiliaPorPacote(string? pacote)
    {
        var p = ItemLista.Criar(TipoItem.PacoteAndroid, pacote)?.Valor;
        if (p is null) return null;
        return Familias.FirstOrDefault(f => f.PacotesAndroid.Any(x => string.Equals(x, p, StringComparison.Ordinal)));
    }

    public static IReadOnlyList<string> ExpandirDominiosFamilia(string dominioNormalizado)
    {
        var f = FamiliaPorDominio(dominioNormalizado);
        return f is null ? [dominioNormalizado] : [.. f.Dominios.Append(dominioNormalizado).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Expande um alvo de cota para todos os domínios, processos Windows e pacotes Android cobertos,
    /// filtrando qualquer item de pornografia ou SafeSearch (defesa em profundidade).
    /// </summary>
    public static ExpansaoAlvo Expandir(
        TipoAlvoCota tipo,
        string alvoNormalizado,
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPornoExternos = null)
    {
        var dominios = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var processos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pacotes = new HashSet<string>(StringComparer.Ordinal);

        void AdicionarDominioSeguro(string? d)
        {
            var n = Dominios.Normalizar(d);
            if (n is null) return;
            if (ClassificadorPornografia.EhDominioPornografia(n, dominiosPornoExternos)
                || ClassificadorPornografia.EhDominioProtegidoSafeSearch(n))
                return;
            dominios.Add(n);
        }

        void AdicionarProcessoSeguro(string? p)
        {
            var n = ItemLista.Criar(TipoItem.ProcessoWindows, p)?.Valor;
            if (n is null || ClassificadorPornografia.EhAppPornografia(n)) return;
            processos.Add(n);
        }

        void AdicionarPacoteSeguro(string? p)
        {
            var n = ItemLista.Criar(TipoItem.PacoteAndroid, p)?.Valor;
            if (n is null || ClassificadorPornografia.EhAppPornografia(n)) return;
            pacotes.Add(n);
        }

        switch (tipo)
        {
            case TipoAlvoCota.Grupo:
                var g = lista.Grupos.FirstOrDefault(x => string.Equals(x.Id, alvoNormalizado, StringComparison.OrdinalIgnoreCase));
                if (g is not null && !ClassificadorPornografia.EhGrupoPornografia(g))
                {
                    foreach (var d in g.Dominios)
                    {
                        AdicionarDominioSeguro(d);
                        if (FamiliaPorDominio(d) is { } fd)
                            foreach (var acomp in fd.Dominios) AdicionarDominioSeguro(acomp);
                    }
                    foreach (var p in g.ProcessosWindows)
                    {
                        AdicionarProcessoSeguro(p);
                        if (FamiliaPorProcesso(p) is { } fp)
                            foreach (var acomp in fp.Dominios) AdicionarDominioSeguro(acomp);
                    }
                    foreach (var pkg in g.PacotesAndroid)
                    {
                        AdicionarPacoteSeguro(pkg);
                        if (FamiliaPorPacote(pkg) is { } fpkg)
                            foreach (var acomp in fpkg.Dominios) AdicionarDominioSeguro(acomp);
                    }
                }
                break;

            case TipoAlvoCota.Dominio:
                AdicionarDominioSeguro(alvoNormalizado);
                if (FamiliaPorDominio(alvoNormalizado) is { } famDom)
                {
                    foreach (var d in famDom.Dominios) AdicionarDominioSeguro(d);
                }
                break;

            case TipoAlvoCota.Processo:
                AdicionarProcessoSeguro(alvoNormalizado);
                if (FamiliaPorProcesso(alvoNormalizado) is { } famProc)
                {
                    foreach (var d in famProc.Dominios) AdicionarDominioSeguro(d);
                }
                break;

            case TipoAlvoCota.Pacote:
                AdicionarPacoteSeguro(alvoNormalizado);
                if (FamiliaPorPacote(alvoNormalizado) is { } famPkg)
                {
                    foreach (var d in famPkg.Dominios) AdicionarDominioSeguro(d);
                }
                break;
        }

        return new ExpansaoAlvo(dominios, processos, pacotes);
    }
}

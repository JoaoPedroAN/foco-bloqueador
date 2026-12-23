package br.foco.bloqueador.nucleo

/** Família de domínios/apps que operam juntos (ex.: app Instagram depende de instagram.com e cdninstagram.com). */
data class FamiliaServico(
    val id: String,
    val dominios: Set<String>,
    val processosWindows: Set<String> = emptySet(),
    val pacotesAndroid: Set<String> = emptySet(),
)

/** Expansão de alvos de uma regra de cota para detecção de sobreposição e cálculo de exceções. */
data class ExpansaoCota(
    val dominios: Set<String> = emptySet(),
    val processos: Set<String> = emptySet(),
    val pacotes: Set<String> = emptySet(),
)

/** Tabela estática pura compartilhada com o Windows para acoplamento App <-> Domínios/CDNs. */
object ServicosRelacionados {
    val familias: List<FamiliaServico> = listOf(
        FamiliaServico(
            id = "instagram",
            dominios = setOf("instagram.com", "cdninstagram.com", "threads.net", "threads.com"),
            pacotesAndroid = setOf("com.instagram.android", "com.instagram.lite", "com.instagram.barcelona"),
        ),
        FamiliaServico(
            id = "youtube",
            dominios = setOf(
                "youtube.com", "youtu.be", "youtube-nocookie.com",
                "googlevideo.com", "ytimg.com", "youtubekids.com",
            ),
            pacotesAndroid = setOf(
                "com.google.android.youtube", "com.google.android.apps.youtube.music",
                "com.google.android.apps.youtube.kids", "app.revanced.android.youtube",
            ),
        ),
        FamiliaServico(
            id = "facebook",
            dominios = setOf("facebook.com", "fb.com", "fbcdn.net", "messenger.com"),
            pacotesAndroid = setOf("com.facebook.katana", "com.facebook.lite", "com.facebook.orca"),
        ),
        FamiliaServico(
            id = "tiktok",
            dominios = setOf("tiktok.com", "tiktokcdn.com", "tiktokv.com"),
            pacotesAndroid = setOf("com.zhiliaoapp.musically", "com.ss.android.ugc.trill"),
        ),
        FamiliaServico(
            id = "x",
            dominios = setOf("x.com", "twitter.com", "twimg.com"),
            pacotesAndroid = setOf("com.twitter.android"),
        ),
        FamiliaServico(
            id = "reddit",
            dominios = setOf("reddit.com", "redd.it", "redditmedia.com"),
            pacotesAndroid = setOf("com.reddit.frontpage"),
        ),
        FamiliaServico(
            id = "telegram",
            dominios = setOf("telegram.org", "t.me", "telegram.me"),
            processosWindows = setOf("telegram.exe"),
            pacotesAndroid = setOf(
                "org.telegram.messenger", "org.telegram.messenger.web", "org.thunderdog.challegram",
            ),
        ),
        FamiliaServico(
            id = "pinterest",
            dominios = setOf("pinterest.com"),
            pacotesAndroid = setOf("com.pinterest"),
        ),
        FamiliaServico(
            id = "kwai",
            dominios = setOf("kwai.com"),
            pacotesAndroid = setOf("com.kwai.video"),
        ),
        FamiliaServico(
            id = "snapchat",
            dominios = setOf("snapchat.com"),
            pacotesAndroid = setOf("com.snapchat.android"),
        ),
        FamiliaServico(
            id = "twitch",
            dominios = setOf("twitch.tv"),
            pacotesAndroid = setOf("tv.twitch.android.app"),
        ),
    )

    fun familiaDoDominio(dominio: String?): FamiliaServico? {
        val host = Dominios.normalizar(dominio) ?: return null
        return familias.firstOrNull { ClassificadorPornografia.contemComSubdominio(it.dominios, host) }
    }

    fun familiaDoProcesso(processo: String?): FamiliaServico? {
        val norm = ItemLista.criar(TipoItem.PROCESSO_WINDOWS, processo)?.valor ?: return null
        return familias.firstOrNull { norm in it.processosWindows }
    }

    fun familiaDoPacote(pacote: String?): FamiliaServico? {
        val norm = ItemLista.criar(TipoItem.PACOTE_ANDROID, pacote)?.valor ?: return null
        return familias.firstOrNull { norm in it.pacotesAndroid }
    }

    fun expandir(regra: RegraCota, lista: ListaBloqueio): ExpansaoCota {
        return when (regra.tipo) {
            TipoAlvoCota.GRUPO -> {
                val g = lista.grupos.firstOrNull { it.id == regra.alvo }
                if (g == null || ClassificadorPornografia.ehGrupoPornografia(g)) {
                    ExpansaoCota()
                } else {
                    val dominios = LinkedHashSet<String>()
                    val processos = LinkedHashSet<String>()
                    val pacotes = LinkedHashSet<String>()
                    for (d in g.dominios) {
                        val norm = Dominios.normalizar(d) ?: continue
                        dominios += norm
                        familiaDoDominio(norm)?.let { dominios += it.dominios }
                    }
                    for (p in g.processosWindows) {
                        val norm = ItemLista.criar(TipoItem.PROCESSO_WINDOWS, p)?.valor ?: continue
                        processos += norm
                        familiaDoProcesso(norm)?.let { dominios += it.dominios }
                    }
                    for (pkg in g.pacotesAndroid) {
                        val norm = ItemLista.criar(TipoItem.PACOTE_ANDROID, pkg)?.valor ?: continue
                        pacotes += norm
                        familiaDoPacote(norm)?.let { dominios += it.dominios }
                    }
                    ExpansaoCota(dominios, processos, pacotes)
                }
            }
            TipoAlvoCota.DOMINIO -> {
                val norm = Dominios.normalizar(regra.alvo) ?: return ExpansaoCota()
                val dominios = LinkedHashSet<String>().apply {
                    add(norm)
                    familiaDoDominio(norm)?.let { addAll(it.dominios) }
                }
                ExpansaoCota(dominios = dominios)
            }
            TipoAlvoCota.PROCESSO -> {
                val norm = ItemLista.criar(TipoItem.PROCESSO_WINDOWS, regra.alvo)?.valor ?: return ExpansaoCota()
                val dominios = familiaDoProcesso(norm)?.dominios.orEmpty()
                ExpansaoCota(dominios = dominios, processos = setOf(norm))
            }
            TipoAlvoCota.PACOTE -> {
                val norm = ItemLista.criar(TipoItem.PACOTE_ANDROID, regra.alvo)?.valor ?: return ExpansaoCota()
                val dominios = familiaDoPacote(norm)?.dominios.orEmpty()
                ExpansaoCota(dominios = dominios, pacotes = setOf(norm))
            }
        }
    }

    fun seSobrepoem(a: ExpansaoCota, b: ExpansaoCota): Boolean {
        if (a.processos.any { it in b.processos }) return true
        if (a.pacotes.any { it in b.pacotes }) return true
        for (da in a.dominios) {
            for (db in b.dominios) {
                if (da == db || da.endsWith(".$db") || db.endsWith(".$da")) return true
            }
        }
        return false
    }
}

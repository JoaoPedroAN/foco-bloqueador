package br.foco.bloqueador.nucleo

import java.text.Normalizer
import java.util.Locale

/**
 * Camada 0 de defesa em profundidade contra pornografia (paridade com Windows).
 *
 * Separação obrigatória (Emenda 1):
 * - [ehDominioPornografia]: apenas pornografia explícita (`stevenblack-porn`, TLDs adultos, domínios/tokens adultos).
 *   Usado como hard-block pelos motores DNS e URL — NUNCA inclui Google/Bing/SafeSearch.
 * - [ehDominioProtegidoSafeSearch]: origens e destinos de SafeSearch (`google.com`, `bing.com`, etc.).
 * - [ehAlvoProibidoParaCota]: rejeita AMBOS (pornografia + SafeSearch + grupos com categoria/lista externa/redirecionamento).
 */
object ClassificadorPornografia {
    const val CODIGO_PORNOGRAFIA_PROIBIDA = "pornografia_proibida"
    const val ERRO_PORNOGRAFIA_PROIBIDA = "Cota diária não é permitida para sites, apps ou filtros relacionados a pornografia."

    private val MARCAS_DIACRITICAS = Regex("\\p{M}+")
    private val SEPARADORES_TEXTO = Regex("[^a-z0-9]+")
    private val SEPARADORES_APP = Regex("[._\\-/\\\\]+")

    private val TOKENS_GRUPO_PORNOGRAFIA = setOf(
        "porn", "porno", "pornografia", "adult", "adulto", "xxx", "nsfw", "hentai", "sexo", "erotic", "erotico",
    )

    private val DOMINIOS_SAFESEARCH = setOf(
        "google.com",
        "bing.com",
        "forcesafesearch.google.com",
        "strict.bing.com",
        "safe.duckduckgo.com",
        "restrict.youtube.com",
        "restrictmoderate.youtube.com",
    )

    private val TLDS_ADULTOS = setOf(
        "xxx", "porn", "sex", "adult", "sexy", "webcam", "cam",
    )

    private val DOMINIOS_PORNOGRAFIA_CONHECIDOS = setOf(
        "pornhub.com", "xvideos.com", "xnxx.com", "xhamster.com", "redtube.com", "youporn.com",
        "tube8.com", "spankbang.com", "eporner.com", "brazzers.com", "chaturbate.com", "stripchat.com",
        "bongacams.com", "livejasmin.com", "cam4.com", "myfreecams.com", "onlyfans.com", "fansly.com",
        "rule34.xxx", "rule34.paheal.net", "nhentai.net", "hanime.tv", "e-hentai.org", "exhentai.org",
        "gelbooru.com", "danbooru.donmai.us", "erome.com", "motherless.com", "tnaflix.com", "beeg.com",
        "txxx.com", "hqporner.com", "missav.com", "missav.ws", "youjizz.com", "drtuber.com",
        "nuvid.com", "sunporno.com", "fapello.com", "coomer.su", "coomer.party", "kemono.su",
        "simpcity.su", "sex.com", "xvids.com", "porntrex.com", "sxyprn.com", "javhd.com",
    )

    private val SUBSTRINGS_DOMINIO_ADULTAS = setOf(
        "porn", "xvideo", "xnxx", "xhamster", "hentai", "nsfw", "onlyfans", "chaturbate",
        "brazzers", "redtube", "youporn", "spankbang", "rule34", "stripchat", "livejasmin",
        "bongacams", "erome", "fapello", "camgirl", "javhd", "missav", "youjizz", "xvids", "txxx",
    )

    private val ROTULOS_EXATOS_ADULTOS = setOf(
        "xxx", "sex", "sexo", "sexy", "adult", "adulto", "putaria", "nudes", "cam4",
    )

    private val SUBSTRINGS_APP_ADULTAS = setOf(
        "porn", "xvideo", "xnxx", "xhamster", "hentai", "nsfw", "onlyfans", "chaturbate",
        "brazzers", "redtube", "youporn", "rule34", "stripchat", "erome",
    )

    private val SEGMENTOS_APP_ADULTOS = setOf(
        "xxx", "sex", "sexo", "adult", "adulto",
    )

    private fun normalizarTexto(texto: String): String =
        Normalizer.normalize(texto.trim().lowercase(Locale.ROOT), Normalizer.Form.NFD)
            .replace(MARCAS_DIACRITICAS, "")

    internal fun contemComSubdominio(conjunto: Set<String>?, hostNormalizado: String): Boolean {
        if (conjunto.isNullOrEmpty()) return false
        var atual = hostNormalizado
        while (true) {
            if (atual in conjunto) return true
            val ponto = atual.indexOf('.')
            if (ponto < 0) return false
            atual = atual.substring(ponto + 1)
        }
    }

    private fun textoTemTokenGrupoPornografia(texto: String): Boolean {
        val norm = normalizarTexto(texto)
        if (norm.isEmpty()) return false
        val tokens = norm.split(SEPARADORES_TEXTO).filter { it.isNotEmpty() }
        if (tokens.any { it in TOKENS_GRUPO_PORNOGRAFIA }) return true
        return TOKENS_GRUPO_PORNOGRAFIA.any { it.length >= 4 && norm.contains(it) }
    }

    /** Verdadeiro para o grupo Pornografia ou qualquer grupo com categorias, listas externas ou redirecionamentos. */
    fun ehGrupoPornografia(g: GrupoBloqueio): Boolean {
        if (textoTemTokenGrupoPornografia(g.id) || textoTemTokenGrupoPornografia(g.nome)) return true
        if (g.categorias.isNotEmpty()) return true
        if (g.listasExternas.isNotEmpty()) return true
        if (g.redirecionamentos.isNotEmpty()) return true
        return false
    }

    /**
     * Origens e destinos protegidos por SafeSearch (ex.: `www.google.com`, `www.bing.com`, `forcesafesearch.google.com`).
     * NÃO gera hard-block de DNS/URL (evita quebrar Google/Bing), apenas impede criação/uso de cota diária.
     */
    fun ehDominioProtegidoSafeSearch(dominio: String?): Boolean {
        val host = Dominios.normalizar(dominio) ?: return false
        return host in DOMINIOS_SAFESEARCH
    }

    /**
     * Pornografia explícita: lista externa (`stevenblack-porn`), TLDs adultos, domínios conhecidos ou tokens adultos.
     * NUNCA retorna `true` para `google.com`, `bing.com`, `drive.google.com` ou sites legítimos de controle.
     */
    fun ehDominioPornografia(dominio: String?, dominiosPornoExternos: Set<String>? = null): Boolean {
        val host = Dominios.normalizar(dominio) ?: return false
        if (contemComSubdominio(dominiosPornoExternos, host)) return true
        if (contemComSubdominio(DOMINIOS_PORNOGRAFIA_CONHECIDOS, host)) return true

        val rotulos = host.split('.')
        if (rotulos.size < 2) return false
        if (rotulos.last() in TLDS_ADULTOS) return true

        for (i in 0 until rotulos.size - 1) {
            val r = rotulos[i]
            if (r in ROTULOS_EXATOS_ADULTOS) return true
            if (SUBSTRINGS_DOMINIO_ADULTAS.any { r.contains(it) }) return true
        }
        return false
    }

    fun ehDominioProibidoParaCota(dominio: String?, dominiosPornoExternos: Set<String>? = null): Boolean =
        ehDominioPornografia(dominio, dominiosPornoExternos) || ehDominioProtegidoSafeSearch(dominio)

    fun ehAppPornografia(appOuPacote: String?): Boolean {
        val raw = appOuPacote?.trim()?.lowercase(Locale.ROOT)?.takeIf { it.isNotEmpty() } ?: return false
        val semExe = raw.removeSuffix(".exe")
        if (SUBSTRINGS_APP_ADULTAS.any { semExe.contains(it) }) return true
        val segmentos = semExe.split(SEPARADORES_APP).filter { it.isNotEmpty() }
        return segmentos.any { it in SEGMENTOS_APP_ADULTOS }
    }

    fun ehPacotePornografia(pacote: String?): Boolean = ehAppPornografia(pacote)

    fun ehAlvoProibidoParaCota(
        tipo: TipoAlvoCota,
        alvo: String,
        lista: ListaBloqueio,
        dominiosPornoExternos: Set<String>? = null,
    ): Boolean {
        return when (tipo) {
            TipoAlvoCota.GRUPO -> {
                if (textoTemTokenGrupoPornografia(alvo)) return true
                val g = lista.grupos.firstOrNull { it.id == alvo } ?: return false
                ehGrupoPornografia(g) ||
                    g.dominios.any { ehDominioProibidoParaCota(it, dominiosPornoExternos) } ||
                    g.processosWindows.any { ehAppPornografia(it) } ||
                    g.pacotesAndroid.any { ehAppPornografia(it) }
            }
            TipoAlvoCota.DOMINIO -> {
                val host = Dominios.normalizar(alvo) ?: return false
                if (ehDominioProibidoParaCota(host, dominiosPornoExternos)) return true
                if (pertenceAGrupoPornografia(lista, dominio = host)) return true
                ServicosRelacionados.familiaDoDominio(host)?.dominios?.any {
                    ehDominioProibidoParaCota(it, dominiosPornoExternos)
                } == true
            }
            TipoAlvoCota.PROCESSO -> {
                val proc = ItemLista.criar(TipoItem.PROCESSO_WINDOWS, alvo)?.valor ?: return false
                if (ehAppPornografia(proc)) return true
                if (pertenceAGrupoPornografia(lista, processo = proc)) return true
                ServicosRelacionados.familiaDoProcesso(proc)?.dominios?.any {
                    ehDominioProibidoParaCota(it, dominiosPornoExternos)
                } == true
            }
            TipoAlvoCota.PACOTE -> {
                val pkg = ItemLista.criar(TipoItem.PACOTE_ANDROID, alvo)?.valor ?: return false
                if (ehAppPornografia(pkg)) return true
                if (pertenceAGrupoPornografia(lista, pacote = pkg)) return true
                ServicosRelacionados.familiaDoPacote(pkg)?.dominios?.any {
                    ehDominioProibidoParaCota(it, dominiosPornoExternos)
                } == true
            }
        }
    }

    private fun pertenceAGrupoPornografia(
        lista: ListaBloqueio,
        dominio: String? = null,
        processo: String? = null,
        pacote: String? = null,
    ): Boolean {
        for (g in lista.grupos) {
            if (!ehGrupoPornografia(g)) continue
            if (dominio != null) {
                val dominiosGrupo = g.dominios.mapNotNull { Dominios.normalizar(it) }.toSet()
                if (contemComSubdominio(dominiosGrupo, dominio)) return true
                if (g.redirecionamentos.any {
                        Dominios.normalizar(it.de) == dominio || Dominios.normalizar(it.para) == dominio
                    }
                ) return true
            }
            if (processo != null && g.processosWindows.any { it.equals(processo, ignoreCase = true) }) return true
            if (pacote != null && pacote in g.pacotesAndroid) return true
        }
        return false
    }
}

package br.foco.bloqueador.nucleo

import java.io.File
import java.time.Duration
import java.time.Instant
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder

class DecisorDeUrlTeste {
    @get:Rule val pasta = TemporaryFolder()
    private val chrome = "com.android.chrome"

    @Test
    fun extraiSomenteHostDaBarra() {
        val casos = mapOf(
            "instagram.com" to "instagram.com",
            "  HTTPS://WWW.Instagram.COM:443/perfil?q=sim#item  " to "instagram.com",
            "m.instagram.com:8443/perfil" to "m.instagram.com",
            "instagram.com./" to "instagram.com",
            "https://mídia.example/café" to "xn--mdia-vpa.example",
            "https://example.com/?q=instagram.com" to "example.com",
            "https://instagram.com@example.com/" to "example.com",
            "https://example.com@instagram.com/" to "instagram.com",
            "https://instagram.com/um caminho" to "instagram.com",
        )
        for ((texto, host) in casos) assertEquals(texto, host, UrlDaBarra.host(texto))
    }

    @Test
    fun ignoraBuscasEnderecosInternosEAutoridadesInvalidas() {
        for (texto in listOf(
            null, "", "   ", "newtab", "Nova guia", "chrome://newtab", "about:blank",
            "chrome-native://newtab", "file://instagram.com/a", "intent://instagram.com/#Intent",
            "javascript:instagram.com", "pesquisar instagram.com", "instagram.com fotos",
            "instagram.com/fotos legais", "https://instagram.com fotos", "instagram.com:99999",
            "instagram.com:abc", "*.instagram.com", ".instagram.com", "instagram.com..",
            "instagram.com\\@example.com", "instagram.com@example.com", "https:///instagram.com",
        )) assertNull(texto, UrlDaBarra.host(texto))
    }

    @Test
    fun tabelaCobreCadaNavegadorEUsaIdsQualificados() {
        val casos = mapOf(
            chrome to "url_bar",
            "com.chrome.beta" to "url_bar",
            "com.chrome.dev" to "url_bar",
            "com.chrome.canary" to "url_bar",
            "com.sec.android.app.sbrowser" to "location_bar_edit_text",
            "org.mozilla.firefox" to "mozac_browser_toolbar_url_view",
            "com.microsoft.emmx" to "url_bar",
            "com.brave.browser" to "url_bar",
        )
        for ((pacote, id) in casos) {
            val ids = Navegadores.idsDaBarra(pacote)
            assertTrue(pacote, "$pacote:id/$id" in ids)
            assertTrue(pacote, ids.all { it.startsWith("$pacote:id/") })
        }
        assertTrue(Navegadores.idsDaBarra("com.android.chrome.outro").isEmpty())
        assertTrue(Navegadores.idsDaBarra(null).isEmpty())
    }

    @Test
    fun bloqueiaSomenteListaAtivaEReleAdicoesDuranteSessao() {
        val ambiente = cenario()
        val decidir = ambiente.decisor
        assertFalse(decidir.deveBloquear(chrome, "instagram.com"))
        ambiente.iniciar()
        assertFalse(decidir.deveBloquear("outro.app", "instagram.com"))
        assertFalse(decidir.deveBloquear(chrome, "https://notinstagram.com"))
        assertFalse(decidir.deveBloquear(chrome, "https://instagram.com.example"))
        assertFalse(decidir.deveBloquear(chrome, "https://drive.google.com/"))
        assertFalse(decidir.deveBloquear(chrome, "example.com?q=instagram.com"))
        assertFalse(decidir.deveBloquear(chrome, "desligado.example"))
        assertTrue(decidir.deveBloquear(chrome, "https://m.instagram.com/fotos"))

        val item = ItemLista.criar(TipoItem.DOMINIO, "recem-adicionado.example")!!
        assertFalse(decidir.deveBloquear(chrome, item.valor))
        ambiente.adicionar(item)
        assertTrue(decidir.deveBloquear(chrome, item.valor))
        ambiente.avancar(60_001)
        assertFalse(decidir.deveBloquear(chrome, item.valor))
    }

    @Test
    fun cooldownSoSuprimeRepeticoesDaMesmaOrigemEDominio() {
        val ambiente = cenario()
        ambiente.iniciar()
        val decidir = ambiente.decisor
        assertTrue(decidir.deveBloquear(chrome, "instagram.com/primeiro"))
        assertFalse(decidir.deveBloquear(chrome, "instagram.com/outro"))
        assertTrue(decidir.deveBloquear("com.brave.browser", "instagram.com"))
        assertFalse(decidir.deveBloquear(chrome, "instagram.com"))
        ambiente.avancar(1000)
        assertTrue(decidir.deveBloquear(chrome, "instagram.com/novo"))
    }

    private fun cenario() = Cenario(pasta.newFolder())

    private class Cenario(pasta: File) {
        private var ms = 0L
        private val inicio = Instant.parse("2026-12-17T15:00:00Z")
        private val listaInicial = ListaBloqueio(grupos = listOf(
            GrupoBloqueio("ligado", "Ligado", dominios = listOf("instagram.com")),
            GrupoBloqueio("desligado", "Desligado", ativo = false, dominios = listOf("desligado.example")),
        ))
        private val arquivo = File(pasta, "lista.json")
        private val controle = ControleSessao(
            pasta,
            Relogios(object : RelogioMonotonico {
                override val agora: Duration get() = Duration.ofMillis(ms)
            }, object : RelogioSistema {
                override val agoraUtc: Instant get() = inicio.plusMillis(ms)
            }, RelogioRedeIndisponivel()),
            Limites(Duration.ofMinutes(1), Duration.ofMinutes(5)),
            { listaInicial },
            {},
        )
        val decisor = DecisorDeUrl(controle) { ms }

        fun iniciar() = assertTrue(controle.iniciar(Duration.ofMinutes(1)).aceita)
        fun avancar(intervaloMs: Long) { ms += intervaloMs }
        fun adicionar(item: ItemLista) = RepositorioLista(arquivo).salvar(listaInicial.comItem(item))
    }
}

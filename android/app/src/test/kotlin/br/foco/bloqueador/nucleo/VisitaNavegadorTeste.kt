package br.foco.bloqueador.nucleo

import java.time.Duration
import java.time.Instant
import org.junit.Assert.*
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder

class VisitaNavegadorTeste {
    @get:Rule val pasta = TemporaryFolder()
    private val navegadores = listOf("com.sec.android.app.sbrowser", "org.mozilla.firefox",
        "com.microsoft.emmx", "com.brave.browser", "com.android.chrome")
    private val mono = MonotonicoFalso(Duration.ZERO)
    private val controle by lazy {
        ControleSessao(pasta.root, Relogios(mono, SistemaFalso(Instant.EPOCH), RedeFalsa()),
            Limites.Dev, { ListaBloqueio(grupos = listOf(GrupoBloqueio("g", "Teste",
                dominios = listOf("instagram.com")))) }, {}).also {
            assertTrue(it.iniciar(Duration.ofMinutes(1)).aceita)
        }
    }
    private val decisor by lazy { DecisorDeUrl(controle) { mono.agora.toMillis() } }

    @Test fun retornoDepoisDeHostLivreNaoEhRajada() {
        val falhas = navegadores.filter { pacote ->
            decisor.aoMudarJanela(pacote)
            assertTrue(pacote, decisor.deveBloquear(pacote, "instagram.com/a"))
            mono.avancar(Duration.ofMillis(180))
            assertFalse(pacote, decisor.deveBloquear(pacote, "https://example.org/?destino=instagram.com"))
            mono.avancar(Duration.ofMillis(180))
            !decisor.deveBloquear(pacote, "https://instagram.com/b")
        }
        assertEquals("retorno após página livre", emptyList<String>(), falhas)
    }

    @Test fun barraAusenteBuscaOuEventoAlheioNaoIniciamOutraVisita() {
        for (pacote in navegadores) {
            decisor.aoMudarJanela(pacote)
            assertTrue(decisor.deveBloquear(pacote, "instagram.com"))
            for (texto in listOf(null, "", "pesquisar instagram.com", "about:blank")) {
                assertFalse(decisor.deveBloquear(pacote, texto))
            }
            assertFalse(decisor.deveBloquear("outro.app", "example.com"))
            mono.avancar(Duration.ofMillis(749))
            assertFalse(decisor.deveBloquear(pacote, "instagram.com/outro"))
            mono.avancar(Duration.ofMillis(1))
            assertTrue(decisor.deveBloquear(pacote, "instagram.com"))
        }
    }

    @Test fun firefoxSeparaInstrucaoSemTransformarBuscaEmDominio() {
        val pacote = "org.mozilla.firefox"
        decisor.aoMudarJanela(pacote)
        fun bloquear(valor: String) = decisor.deveBloquear(pacote, Navegadores.enderecoFirefox(valor))
        assertFalse(bloquear(" example.com. Search or enter address"))
        assertFalse(bloquear(" busca instagram.com. Search or enter address"))
        assertFalse(bloquear(" https://example.com/?q=instagram.com. Search or enter address"))
        assertTrue(bloquear(" instagram.com. Search or enter address"))
    }

    @Test fun firefoxComposeSoAceitaDescricaoDaBarraConhecida() {
        val pacote = "org.mozilla.firefox"
        val tag = "ADDRESSBAR_URL_BOX"
        assertFalse(Navegadores.barraCompose("com.brave.browser", tag))
        assertFalse(Navegadores.barraCompose("$pacote.outro", tag))
        assertFalse(Navegadores.barraCompose(pacote, "${tag}_EDIT"))
        assertFalse(Navegadores.barraCompose(pacote, null))
        assertTrue(Navegadores.barraCompose(pacote, tag))
        decisor.aoMudarJanela(pacote)
        assertFalse(decisor.deveBloquear(pacote, "example.com"))
        assertTrue(decisor.deveBloquear(pacote, "instagram.com"))
        mono.avancar(Duration.ofMinutes(1))
        assertFalse(decisor.deveBloquear(pacote, "instagram.com"))
    }

    @Test fun expirarEntreOrigemEDestinoLiberaTodos() {
        decisor.aoMudarJanela(navegadores.first())
        assertFalse(decisor.deveBloquear(navegadores.first(), "example.org"))
        mono.avancar(Duration.ofMinutes(1))
        for (pacote in navegadores) {
            decisor.aoMudarJanela(pacote)
            assertFalse(decisor.deveBloquear(pacote, "https://instagram.com/"))
        }
    }
}

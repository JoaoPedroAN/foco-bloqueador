package br.foco.bloqueador.nucleo

import br.foco.bloqueador.BuildConfig
import java.nio.file.Files
import java.time.Duration
import java.time.Instant
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Assume.assumeFalse
import org.junit.Test

class LojasAppsTeste {
    private val playStore = "com.android.vending"
    private val galaxyStore = "com.sec.android.app.samsungapps"

    @Test
    fun listaDeProducaoIncluiEBloqueiaLojasDeApps() {
        val lista = ListaPadrao.carregar(dev = false)
        assertEquals(emptyList<String>(), lista.validar())
        val grupo = lista.grupos.firstOrNull { it.id == "lojas-apps" }
        assertNotNull("grupo lojas-apps deve existir na lista padrão", grupo)
        assertTrue(grupo!!.ativo)
        assertTrue(lista.bloqueiaPacote(playStore))
        assertTrue(lista.bloqueiaPacote(galaxyStore))
    }

    @Test
    fun decisorBloqueiaLojasDuranteSessaoELiberaFora() {
        val t0 = Instant.parse("2026-12-20T10:00:00Z")
        val pasta = Files.createTempDirectory("foco-lojas").toFile()
        val mono = MonotonicoFalso(Duration.ofHours(10))
        val sistema = SistemaFalso(t0)
        val rede = RedeFalsa(t0)
        val lista = ListaPadrao.carregar(dev = false)
        val controle = ControleSessao(pasta, Relogios(mono, sistema, rede), Limites.Producao, { lista }, {})
        val decisor = DecisorDeApps(controle, ignorados = setOf("br.foco.bloqueador", "com.android.systemui"))

        assertEquals(AcaoApp.Nada, decisor.aoAbrirJanela(playStore))
        assertEquals(AcaoApp.Nada, decisor.aoAbrirJanela(galaxyStore))

        assertTrue(controle.iniciar(Duration.ofMinutes(30)).aceita)
        assertTrue(decisor.aoAbrirJanela(playStore) is AcaoApp.Bloquear)
        assertTrue(decisor.aoAbrirJanela(galaxyStore) is AcaoApp.Bloquear)

        mono.avancar(Duration.ofMinutes(31))
        sistema.agoraUtc += Duration.ofMinutes(31)
        rede.hora = rede.hora?.plus(Duration.ofMinutes(31))
        assertEquals(AcaoApp.Nada, decisor.aoAbrirJanela(playStore))
        assertEquals(AcaoApp.Nada, decisor.aoAbrirJanela(galaxyStore))
    }

    @Test
    fun listaAtualDeProducaoBloqueiaLojasDeApps() {
        assumeFalse(BuildConfig.EH_DEV)
        assertTrue(ListaPadrao.atual.bloqueiaPacote(playStore))
        assertTrue(ListaPadrao.atual.bloqueiaPacote(galaxyStore))
    }
}

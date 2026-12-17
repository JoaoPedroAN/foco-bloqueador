package br.foco.bloqueador.nucleo

import java.time.Duration
import java.time.Instant
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class RelogioRedeHttpTeste {
    private val t0 = Instant.parse("2026-12-20T10:00:00Z")
    private fun fonte(i: Instant?): () -> Instant? = { i }
    private fun lanca(): () -> Instant? = { throw java.io.IOException("sem rede") }

    @Test
    fun antesDeAtualizarNaoHaHora() {
        assertNull(RelogioRedeHttp(listOf(fonte(t0)), MonotonicoFalso(Duration.ZERO)).obterHoraUtc())
    }

    @Test
    fun usaAMedianaDeTresFontes() {
        val r = RelogioRedeHttp(listOf(fonte(t0), fonte(t0.plusSeconds(2)), fonte(t0.plusSeconds(4))), MonotonicoFalso(Duration.ZERO))
        r.atualizar()
        assertEquals(t0.plusSeconds(2), r.obterHoraUtc())
    }

    @Test
    fun duasFontesQueConcordamBastam() {
        val r = RelogioRedeHttp(listOf(fonte(t0), lanca(), fonte(t0.plusSeconds(1))), MonotonicoFalso(Duration.ZERO))
        r.atualizar()
        assertEquals(t0.plusSeconds(1), r.obterHoraUtc())
    }

    @Test
    fun umaFonteSoNaoVale() {
        val r = RelogioRedeHttp(listOf(fonte(t0), lanca(), fonte(null)), MonotonicoFalso(Duration.ZERO))
        r.atualizar()
        assertNull(r.obterHoraUtc())
    }

    @Test
    fun fontesQueDiscordamMaisDe5MinutosNaoValem() {
        val r = RelogioRedeHttp(listOf(fonte(t0), fonte(t0.plusSeconds(400)), fonte(t0.plusSeconds(800))), MonotonicoFalso(Duration.ZERO))
        r.atualizar()
        assertNull(r.obterHoraUtc())
    }

    @Test
    fun aHoraDoCacheAndaComOContadorMonotonicoEExpiraEmUmaHora() {
        val mono = MonotonicoFalso(Duration.ofHours(5))
        val r = RelogioRedeHttp(listOf(fonte(t0), fonte(t0)), mono)
        r.atualizar()
        mono.avancar(Duration.ofMinutes(10))
        assertEquals(t0.plusSeconds(600), r.obterHoraUtc())
        mono.avancar(Duration.ofMinutes(51))
        assertNull(r.obterHoraUtc())
    }

    @Test
    fun fonteQueTravaNaoImpedeAsOutras() {
        val r = RelogioRedeHttp(listOf(fonte(t0), fonte(t0), { Thread.sleep(60_000); t0 }), MonotonicoFalso(Duration.ZERO), esperaMaxima = Duration.ofMillis(500))
        val inicio = System.currentTimeMillis()
        r.atualizar()
        assertEquals(t0, r.obterHoraUtc())
        assert(System.currentTimeMillis() - inicio < 5_000)
    }
}

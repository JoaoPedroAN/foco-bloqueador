package br.foco.bloqueador.nucleo

import java.time.Duration
import java.time.Instant
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class PrazoOfflineTeste {
    private val inicio = Instant.parse("2026-12-19T10:00:00Z")
    private val duracao = Duration.ofMinutes(4)
    private val fim = inicio + duracao
    private val rede = RedeFalsa().apply { hora = null }
    private val sistema = SistemaFalso(inicio)
    private val relogios = Relogios(MonotonicoFalso(Duration.ZERO), sistema, rede)

    private fun restaurar(): Sessao {
        val antes = Relogios(MonotonicoFalso(Duration.ofHours(1)), sistema, rede)
        val salva = Sessao.iniciar(duracao, antes, Limites.Dev).sessao!!.gerarEstado()
        sistema.agoraUtc = inicio.plusSeconds(60)
        return Sessao.restaurar(EstadoSessao.deJson(salva.paraJson()), relogios)
    }

    @Test fun reconexaoAposRebootNaoDevolveOTempoDesligado() {
        val sessao = restaurar()
        rede.hora = inicio.plusSeconds(60)
        sessao.ressincronizar(relogios)
        assertEquals(fim, sessao.fimUtc)
        assertEquals(Duration.ofMinutes(3), sessao.tempoRestante)
        assertFalse(sessao.iniciadaSemRede)
        assertTrue(sessao.ativa)
    }

    @Test fun prazoVencidoNaReconexaoNaoReabreAoRecarregar() {
        val sessao = restaurar()
        rede.hora = fim.plusSeconds(1)
        sessao.ressincronizar(relogios)
        assertFalse(sessao.ativa)
        rede.hora = null
        assertFalse(Sessao.restaurar(sessao.gerarEstado(), relogios).ativa)
    }
}

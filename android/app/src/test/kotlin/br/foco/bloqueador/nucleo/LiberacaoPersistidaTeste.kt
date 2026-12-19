package br.foco.bloqueador.nucleo

import java.time.Duration
import java.time.Instant
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder

/** R4: cada leitura usa um novo controle e o arquivo real, sem gravar manualmente na saída. */
class LiberacaoPersistidaTeste {
    @get:Rule val pasta = TemporaryFolder()
    private val inicio = Instant.parse("2026-12-19T10:00:00Z")
    private val fim = inicio.plusSeconds(240)
    private val sistema = SistemaFalso(inicio)
    private val rede = RedeFalsa()
    private val mono = MonotonicoFalso(Duration.ZERO)

    private fun abrir(contador: MonotonicoFalso = MonotonicoFalso(Duration.ZERO)) = ControleSessao(
        pasta.root, Relogios(contador, sistema, rede), Limites.Dev,
        { ListaBloqueio.deJson("""{"grupos":[]}""") }, {},
    ).also { it.carregar() }

    private fun iniciar(): ControleSessao = abrir(mono).also {
        assertTrue(it.iniciar(Duration.ofMinutes(4)).aceita)
        assertEquals(fim, it.fimUtc)
    }

    private fun conferirLivreSemRede() {
        rede.hora = null
        sistema.agoraUtc = inicio.minusSeconds(3600)
        val novo = abrir()
        assertFalse("Arquivo reativou uma sessão já vencida", novo.bloqueioAtivo)
        assertEquals(Duration.ZERO, novo.sessao!!.tempoRestante)
    }

    @Test fun vencimentoVistoAoCarregarNaoVoltaSemRede() {
        iniciar()
        rede.hora = fim
        assertFalse(abrir().bloqueioAtivo)
        conferirLivreSemRede()
    }

    @Test fun vencimentoNoTickNaoDependeDeOnDestroy() {
        val controle = iniciar()
        mono.avancar(Duration.ofSeconds(240))
        controle.tick()
        assertFalse(controle.bloqueioAtivo)
        conferirLivreSemRede()
    }

    @Test fun reconexaoNoMeioDaSessaoNaoDevolveMinutosAoPerderRede() {
        iniciar()
        rede.hora = inicio.plusSeconds(120)
        val recuperada = abrir()
        assertEquals(fim, recuperada.fimUtc)
        assertEquals(Duration.ofMinutes(2), recuperada.tempoRestante())
        rede.hora = null
        assertEquals(Duration.ofMinutes(2), abrir().tempoRestante())
    }

    @Test fun redeVoltaNoLimiteDuranteRecuperacao() {
        iniciar()
        val provisoria = abrir()
        assertTrue(provisoria.bloqueioAtivo)
        rede.hora = fim
        provisoria.tick()
        assertFalse(provisoria.bloqueioAtivo)
        conferirLivreSemRede()
    }

    @Test fun guardaDoServicoConstataOFimAntesDoUltimoTick() {
        val controle = iniciar()
        mono.avancar(Duration.ofMinutes(4))
        // A condição do while do serviço vem antes do tick. O processo pode morrer aqui.
        assertFalse(controle.bloqueioAtivo)
        conferirLivreSemRede()
    }

    @Test fun erroDeGravacaoNaoImpedeLiberacaoNemDescartaNovaTentativa() {
        val controle = iniciar()
        val obstaculo = pasta.newFolder("sessao.json.tmp")
        mono.avancar(Duration.ofMinutes(4))
        assertFalse(controle.bloqueioAtivo)
        assertTrue(obstaculo.delete())
        assertFalse(controle.bloqueioAtivo)
        conferirLivreSemRede()
    }
}

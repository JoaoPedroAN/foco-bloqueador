package br.foco.bloqueador.nucleo

import br.foco.bloqueador.ResultadoAgenda
import br.foco.bloqueador.solicitarJanela
import java.time.Duration
import java.time.LocalDate
import java.time.ZoneId
import org.junit.Assert.*
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder

class RecuperacaoAgendaTeste {
    @get:Rule val pasta = TemporaryFolder()
    private val domingo = LocalDate.of(2026, 12, 20).atTime(23, 59).atZone(ZoneId.systemDefault()).toInstant()
    private val rede = RedeFalsa(domingo)
    private val relogios = Relogios(MonotonicoFalso(Duration.ZERO), SistemaFalso(domingo.minusSeconds(3600)), rede)
    private val janela = Horario(setOf(7), 1438, 5, true)
    private val arquivo get() = pasta.root.resolve("agenda.json")
    private fun controle() = ControleSessao(pasta.root, relogios, Limites.Producao,
        { error("não deve carregar lista") }, {})

    @Test fun recuperaLeituraNoMesmoProcessoSemRegravarPeloPainel() {
        val c = controle()
        assertTrue(arquivo.mkdir()) // leitura falha por I/O, não é arquivo ausente
        assertFalse(c.janelaAtiva)
        assertTrue(arquivo.delete())
        RepositorioAgenda(arquivo).salvar(Agenda(listOf(janela)))
        assertTrue("a janela recuperada deve ser consultada", c.janelaAtiva)
        assertEquals(domingo.plusSeconds(360), c.fimUtc)
    }

    @Test fun naoSobrescreveAgendaIlegivelAoEditar() {
        val c = controle()
        val parcial = "{\"regras\":["
        arquivo.writeText(parcial)
        assertFalse(c.salvarAgenda(listOf(janela)))
        assertEquals(parcial, arquivo.readText())
        assertFalse(c.salvarAgenda(null))
        assertEquals(parcial, arquivo.readText())
    }

    @Test fun repeticaoNaExpiracaoUsaRedeSemReabrir() {
        val c = controle()
        assertTrue(c.salvarAgenda(listOf(janela)))
        var pedidos = 0
        fun tentar(n: Int) = solicitarJanela(c.janelaAtiva, n, {}) {
            pedidos++
            throw IllegalStateException()
        }
        assertEquals(ResultadoAgenda.REPETIR, tentar(0))
        rede.hora = domingo.plusSeconds(359)
        assertEquals(ResultadoAgenda.REPETIR, tentar(1))
        rede.hora = domingo.plusSeconds(360)
        assertEquals(ResultadoAgenda.OCIOSA, tentar(2))
        assertEquals(2, pedidos)
    }

    @Test fun reducaoNaViradaNaoEncurtaManualNemReviveJanela() {
        val c = controle()
        val virada = domingo.plusSeconds(60)
        rede.hora = virada.minusSeconds(86400)
        assertTrue(c.salvarAgenda(listOf(janela)))
        assertTrue(c.salvarAgenda(emptyList()))
        rede.hora = domingo
        assertEquals(virada, c.fimUtc)
        assertEquals(domingo.plusSeconds(180), c.preverFim(domingo, 3))
        rede.hora = virada
        assertFalse(c.janelaAtiva)
        assertEquals(Agenda(), controle().agenda())
    }
}

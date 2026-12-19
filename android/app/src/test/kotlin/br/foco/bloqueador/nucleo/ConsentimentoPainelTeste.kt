package br.foco.bloqueador.nucleo

import java.time.Duration
import java.time.LocalDate
import java.time.ZoneId
import org.junit.Assert.*
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder

class ConsentimentoPainelTeste {
    @get:Rule val pasta = TemporaryFolder()
    private val inicio = LocalDate.of(2026, 12, 20).atTime(23, 58).atZone(ZoneId.systemDefault()).toInstant()
    private val duracao = Duration.ofMinutes(5)
    private val mono = MonotonicoFalso(Duration.ZERO)
    private val rede = RedeFalsa(inicio)
    private val janela = listOf(Horario(setOf(1), 3, 9, true), Horario(setOf(1), 9, 15, true))
    private fun abrir() = ControleSessao(pasta.root, Relogios(mono, SistemaFalso(inicio), rede),
        Limites.Dev, { ListaBloqueio.deJson("""{"grupos":[]}""") }, {}).also { it.carregar() }

    @Test fun agendaIlegivelNaoAutorizaConfirmacaoParcial() {
        val arquivo = pasta.root.resolve("agenda.json")
        arquivo.writeText("{")
        val c = abrir()
        val resposta = c.iniciar(duracao, inicio.plusSeconds(300).epochSecond / 60)
        assertFalse("não aceitar sem conhecer o prazo efetivo", resposta.aceita)
        assertEquals("agenda_indisponivel", resposta.motivo)
        assertFalse(pasta.root.resolve("sessao.json").exists())
        assertEquals("{", arquivo.readText())
        RepositorioAgenda(arquivo).salvar(Agenda(janela))
        assertEquals("fim_confirmado_mudou", c.iniciar(duracao, inicio.plusSeconds(300).epochSecond / 60).motivo)
        assertFalse(pasta.root.resolve("sessao.json").exists())
    }

    @Test fun uniaoContiguaAposRevisaoExigeNovoAceiteNaVirada() {
        val c = abrir()
        val antes = c.preverFim(inicio, 5)
        assertEquals(inicio.plusSeconds(300), antes)
        assertTrue(c.salvarAgenda(janela))
        assertEquals("fim_confirmado_mudou", c.iniciar(duracao, antes.epochSecond / 60).motivo)
        assertFalse(pasta.root.resolve("sessao.json").exists())
        val depois = c.preverFim(inicio, 5)
        assertEquals(inicio.plusSeconds(1020), depois)
        assertTrue(c.iniciar(duracao, depois.epochSecond / 60).aceita)
        assertEquals(depois, abrir().fimUtc)
    }

    @Test fun remocaoPersisteSoDepoisDaExpiracao() {
        val c = abrir()
        val item = ItemLista.criar(TipoItem.DOMINIO, "example.org")!!
        assertTrue(c.iniciar(duracao, inicio.plusSeconds(300).epochSecond / 60).aceita)
        assertNull(c.adicionarItem(item))
        assertNotNull(c.editarLista { error("não editar durante sessão") })
        assertTrue(abrir().lista().grupos.any { item.valor in it.dominios })
        mono.avancar(duracao)
        rede.hora = inicio.plus(duracao)
        assertNull(c.editarLista { lista -> ListaBloqueio(lista.versao,
            lista.grupos.map { it.copy(dominios = it.dominios - item.valor) }) })
        assertFalse(abrir().lista().grupos.any { item.valor in it.dominios })
    }
}

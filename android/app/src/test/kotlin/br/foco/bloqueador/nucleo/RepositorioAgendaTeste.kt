package br.foco.bloqueador.nucleo

import java.io.File
import java.time.Duration
import java.time.Instant
import java.time.ZoneOffset
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder

class RepositorioAgendaTeste {
    @get:Rule val pasta = TemporaryFolder()
    private val t0 = Instant.parse("2026-12-21T12:05:00Z")
    private val arquivo get() = File(pasta.root, "agenda.json")
    private val backup get() = File(pasta.root, "agenda.json.corrompida")

    @Test
    fun salvarRecusaAgendaSemJanelaMinimaDe30Minutos() {
        val repo = RepositorioAgenda(arquivo)
        val bloqueio24h = Agenda(
            regras = listOf(
                Horario((1..7).toSet(), 0, 720, true),
                Horario((1..7).toSet(), 720, 0, true),
            ),
        )
        try {
            repo.salvar(bloqueio24h)
            fail("deveria recusar salvar agenda 24h")
        } catch (_: IllegalArgumentException) {
        }
        assertFalse(arquivo.exists())
    }

    @Test
    fun carregarLancaAgendaInseguraParaLegadoDe1MinutoLivre() {
        arquivo.writeText(
            """{"regras":[
                {"dias":[1,2,3,4,5,6,7],"inicio":0,"fim":720,"ligado":true},
                {"dias":[1,2,3,4,5,6],"inicio":720,"fim":0,"ligado":true},
                {"dias":[7],"inicio":720,"fim":1439,"ligado":true}
            ]}""",
        )
        try {
            RepositorioAgenda(arquivo).carregar()
            fail("deveria lançar AgendaInseguraException")
        } catch (_: AgendaInseguraException) {
        }
    }

    @Test
    fun controleColocaAgendaLegada24hEmQuarentenaSemCancelarSessaoManual() {
        arquivo.writeText(
            """{"regras":[
                {"dias":[1,2,3,4,5,6,7],"inicio":0,"fim":720,"ligado":true},
                {"dias":[1,2,3,4,5,6,7],"inicio":720,"fim":0,"ligado":true}
            ]}""",
        )
        val mono = MonotonicoFalso(Duration.ofHours(1))
        val sistema = SistemaFalso(t0)
        val rede = RedeFalsa(t0)
        val logs = mutableListOf<String>()
        val controle = ControleSessao(
            pasta.root,
            Relogios(mono, sistema, rede),
            Limites.Producao,
            { ListaPadrao.carregar(dev = false) },
            { logs += it },
            zonaFornecida = { ZoneOffset.UTC },
        )

        // Inicia sessão manual antes ou durante a verificação da agenda legada.
        assertTrue(controle.iniciar(Duration.ofMinutes(15)).aceita)
        assertTrue(controle.manualAtiva)
        assertFalse("agenda legada 24h não deve manter janela ativa", controle.janelaAtiva)
        assertTrue("sinaliza quarentena para revisão na UI", controle.agendaLegadaEmQuarentena)
        assertTrue("backup .corrompida deve existir", backup.isFile)
        assertTrue("agenda ativa deve ter sido zerada com segurança", controle.agenda().regras.isEmpty())
        assertTrue("sessão manual permanece ativa até terminar", controle.bloqueioAtivo)
        assertTrue(logs.any { it.contains("quarentena") })

        // Quando a sessão manual termina, o desbloqueio ocorre normalmente (sem lockout).
        mono.avancar(Duration.ofMinutes(16))
        sistema.agoraUtc = t0.plus(Duration.ofMinutes(16))
        rede.hora = sistema.agoraUtc
        assertFalse(controle.bloqueioAtivo)

        // Ao salvar nova agenda segura, o aviso de quarentena limpa.
        val erro = controle.salvarAgendaDetalhado(listOf(Horario(setOf(1), 60, 120, true)))
        assertNull(erro)
        assertFalse(controle.agendaLegadaEmQuarentena)
    }

    @Test
    fun propostaInseguraEmDiscoPreservaRegrasVigentesEQuarentena() {
        arquivo.writeText(
            """{"regras":[
                {"dias":[1,2,3,4,5,6,7],"inicio":0,"fim":720,"ligado":true},
                {"dias":[1,2,3,4,5,6,7],"inicio":750,"fim":0,"ligado":true}
            ],"proposta":[
                {"dias":[1,2,3,4,5,6,7],"inicio":30,"fim":740,"ligado":true},
                {"dias":[1,2,3,4,5,6,7],"inicio":770,"fim":30,"ligado":true}
            ],"aplica":"2026-12-22T12:05:00Z"}""",
        )
        val controle = ControleSessao(
            pasta.root,
            Relogios(MonotonicoFalso(Duration.ZERO), SistemaFalso(t0), RedeFalsa(t0)),
            Limites.Producao,
            { ListaPadrao.carregar(dev = false) },
            {},
            zonaFornecida = { ZoneOffset.UTC },
        )
        val agenda = controle.agenda()
        assertEquals(2, agenda.regras.size)
        assertNull("proposta insegura deve ter sido descartada", agenda.proposta)
        assertNull(agenda.aplica)
        assertTrue(backup.isFile)
        assertTrue(controle.agendaLegadaEmQuarentena)
    }

    @Test
    fun salvarAgendaDetalhadoRetornaMensagemDescritivaParaLockout() {
        val controle = ControleSessao(
            pasta.root,
            Relogios(MonotonicoFalso(Duration.ZERO), SistemaFalso(t0), RedeFalsa(t0)),
            Limites.Producao,
            { ListaPadrao.carregar(dev = false) },
            {},
            zonaFornecida = { ZoneOffset.UTC },
        )
        val erro = controle.salvarAgendaDetalhado(
            listOf(
                Horario((1..7).toSet(), 0, 720, true),
                Horario((1..7).toSet(), 749, 0, true),
            ),
        )
        assertNotNull(erro)
        assertTrue(erro!!.contains("30 minutos"))
    }
}

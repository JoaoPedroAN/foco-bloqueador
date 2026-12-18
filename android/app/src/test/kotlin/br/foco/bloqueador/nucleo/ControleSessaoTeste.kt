package br.foco.bloqueador.nucleo

import java.io.File
import java.nio.file.Files
import java.time.Duration
import java.time.Instant
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** Cenário completo do serviço (sem Android): arquivos reais numa pasta temporária e relógios falsos. */
class ControleSessaoTeste {
    private val t0 = Instant.parse("2026-12-20T10:00:00Z")
    private val pasta: File = Files.createTempDirectory("foco-controle").toFile()
    private var mono = MonotonicoFalso(Duration.ofHours(10))
    private val sistema = SistemaFalso(t0)
    private val rede = RedeFalsa(t0)
    private val logs = mutableListOf<String>()
    private var pedidosDeRede = 0
    private val listaBase = ListaBloqueio.deJson("""{"grupos":[{"id":"g","ativo":true,"dominios":["a.com"]}]}""")

    private fun avancar(d: Duration) {
        mono.avancar(d); sistema.agoraUtc += d
        rede.hora = rede.hora?.plus(d)
    }

    private fun controle(limites: Limites = Limites.Producao) = ControleSessao(
        pasta, Relogios(mono, sistema, rede), limites, { listaBase }, { logs += it },
        atualizarRede = { pedidosDeRede++ },
    )

    /** Reinicia o aparelho: contador zera, `fora` de tempo passa, e o app volta com novo objeto. */
    private fun reiniciar(fora: Duration, comRede: Boolean): ControleSessao {
        sistema.agoraUtc += fora
        rede.hora = if (comRede) (rede.hora ?: t0).plus(fora) else null
        mono = MonotonicoFalso(Duration.ofSeconds(2))
        return controle().also { it.carregar() }
    }

    private fun janela(de: Int, ate: Int): Horario {
        val local = t0.atZone(java.time.ZoneId.systemDefault()).plusMinutes(de.toLong())
        val minuto = local.hour * 60 + local.minute
        return Horario(setOf(local.dayOfWeek.value), minuto, (minuto + ate - de) % 1440, true)
    }

    @Test fun confirmacaoIncluiJanelaFuturaEContigua() {
        val c = controle()
        assertTrue(c.salvarAgenda(listOf(janela(10, 40), janela(40, 70))))
        val fim = t0.plusSeconds(70 * 60)
        assertTrue("deve aceitar o fim efetivo", c.iniciar(Duration.ofMinutes(25), fim.epochSecond / 60).aceita)
        assertEquals(fim, c.fimUtc)
    }

    @Test fun confirmacaoAnteriorNaoAutorizaNovaAgenda() {
        val c = controle()
        val anterior = t0.epochSecond / 60 + 25
        assertTrue(c.salvarAgenda(listOf(janela(10, 70))))
        assertEquals("fim_confirmado_mudou", c.iniciar(Duration.ofMinutes(25), anterior).motivo)
        assertFalse(File(pasta, "sessao.json").exists())
    }

    @Test fun confirmacaoDuranteJanela() {
        val c = controle()
        assertTrue(c.salvarAgenda(listOf(janela(-10, 70))))
        assertTrue(c.iniciar(Duration.ofMinutes(25), t0.epochSecond / 60 + 70).aceita)
    }

    @Test fun fimExatoDaJanelaNaoEstendeManual() {
        val c = controle()
        assertTrue(c.salvarAgenda(listOf(janela(-60, 0))))
        assertTrue(c.iniciar(Duration.ofMinutes(25), t0.epochSecond / 60 + 25).aceita)
        assertEquals(t0.plusSeconds(1500), c.fimUtc)
    }

    @Test fun fusoERedeMudamConsultaSemRegravarAgenda() {
        val original = java.util.TimeZone.getDefault()
        try {
            java.util.TimeZone.setDefault(java.util.TimeZone.getTimeZone("UTC"))
            val c = controle()
            sistema.agoraUtc = t0.minusSeconds(7200)
            assertTrue(c.salvarAgenda(listOf(janela(-5, 60))))
            assertTrue(c.janelaAtiva)
            rede.hora = null
            assertFalse(c.janelaAtiva)
            rede.hora = t0
            assertTrue(c.janelaAtiva)
            java.util.TimeZone.setDefault(java.util.TimeZone.getTimeZone("Asia/Tokyo"))
            assertFalse(c.janelaAtiva)
            assertFalse(controle().janelaAtiva)
        } finally {
            java.util.TimeZone.setDefault(original)
        }
    }

    @Test fun transicoesSazonaisUsamResolucaoLocalDoJava() {
        val zona = java.time.ZoneId.of("America/New_York")
        val domingo = setOf(7)
        val primavera = Agenda(listOf(Horario(domingo, 150, 240, true)))
        // 02:30 inexistente avança para 03:30.
        assertEquals(false to Instant.parse("2026-03-08T07:30:00Z"),
            primavera.consultar(Instant.parse("2026-03-08T07:00:00Z"), zona))
        val outono = Agenda(listOf(Horario(domingo, 90, 120, true)))
        for (hora in listOf("05:45", "06:45")) {
            assertEquals(true to Instant.parse("2026-11-01T07:00:00Z"),
                outono.consultar(Instant.parse("2026-11-01T${hora}:00Z"), zona))
        }
    }

    @Test fun agendaNaoAtivaQuandoDesabilitada() {
        val c = ControleSessao(pasta, Relogios(mono, sistema, rede), Limites.Producao,
            { listaBase }, {}, agendaHabilitada = false)
        assertFalse(c.salvarAgenda(listOf(Horario(setOf(7), 600, 660, true))))
        assertFalse(c.bloqueioAtivo)
    }

    @Test fun agendaRecusaLimitesEConservaEstadoEmErroDeEscrita() {
        val c = controle()
        for (minutos in listOf(0, 4, 721)) {
            assertFalse(c.salvarAgenda(listOf(Horario(setOf(1), 0, minutos, true))))
        }
        assertFalse(c.salvarAgenda(listOf(Horario(emptySet(), 0, 5, true))))
        val regras = listOf(Horario(setOf(1), 0, 720, true))
        assertTrue(c.salvarAgenda(regras))
        assertTrue(File(pasta, "agenda.json.tmp").mkdir())
        assertFalse(c.salvarAgenda(emptyList()))
        assertEquals(Agenda(regras), c.agenda())
        assertEquals(Agenda(regras), controle().agenda())
    }

    @Test fun agendaPersisteESomaManualSemLiberarEdicao() {
        val c = controle()
        val local = t0.atZone(java.time.ZoneId.systemDefault())
        val minuto = local.hour * 60 + local.minute
        val regra = Horario(setOf(local.dayOfWeek.value), minuto, (minuto + 10) % 1440, true)
        assertTrue(c.salvarAgenda(listOf(regra)))
        val novo = reiniciar(Duration.ofMinutes(1), true)
        assertTrue(novo.bloqueioAtivo)
        assertFalse(novo.salvarAgenda(emptyList()))
        assertNotNull(novo.editarLista { it })
        assertTrue(novo.iniciar(Duration.ofMinutes(15)).aceita)
        assertEquals(t0.plusSeconds(960), novo.fimUtc)
        avancar(Duration.ofMinutes(10))
        assertFalse(novo.janelaAtiva)
        assertTrue(novo.bloqueioAtivo)
        avancar(Duration.ofMinutes(5))
        assertFalse(novo.bloqueioAtivo)
        assertTrue(novo.salvarAgenda(emptyList()))
        assertNotNull(reiniciar(Duration.ZERO, true).agenda().aplica)
        avancar(Duration.ofHours(24))
        assertTrue(novo.agenda().regras.isEmpty())
    }

    @Test fun naoGravaSessaoComHorarioDiferenteDaConfirmacao() {
        val c = controle()
        val duracao = Duration.ofMinutes(5)
        val aprovado = t0.plus(duracao).epochSecond / 60
        avancar(Duration.ofMinutes(3))
        assertEquals("fim_confirmado_mudou", c.iniciar(duracao, aprovado).motivo)
        assertFalse(File(pasta, "sessao.json").exists())
        assertFalse(c.bloqueioAtivo)
        val atualizado = t0.plus(Duration.ofMinutes(8))
        assertTrue(c.iniciar(duracao, atualizado.epochSecond / 60).aceita)
        assertEquals(atualizado, c.fimUtc)
    }

    @Test fun confirmaOfflineUsaRelogioLocalERessincronizaSemAmpliarDuracao() {
        val c = controle()
        val duracao = Duration.ofMinutes(5)
        rede.hora = null
        val prazo = t0.plus(duracao).epochSecond / 60
        assertTrue(c.iniciar(duracao, prazo).aceita)
        assertEquals(t0.plus(duracao), c.fimUtc)
        assertTrue(File(pasta, "sessao.json").isFile)
        sistema.agoraUtc = t0.plus(Duration.ofHours(3))
        assertTrue(c.bloqueioAtivo)
        mono.avancar(Duration.ofMinutes(2))
        rede.hora = t0.plus(Duration.ofMinutes(2))
        c.tick()
        assertTrue(c.bloqueioAtivo)
        assertEquals(Duration.ofMinutes(3), c.tempoRestante())
        assertEquals(t0.plus(duracao), c.fimUtc)
    }

    @Test fun confirmaOfflineRecusaQuandoMudouOMinutoApresentado() {
        val c = controle()
        rede.hora = null
        val duracao = Duration.ofMinutes(5)
        val prazo = t0.plus(duracao).epochSecond / 60
        avancar(Duration.ofMinutes(1))
        assertEquals("fim_confirmado_mudou", c.iniciar(duracao, prazo).motivo)
        assertFalse(File(pasta, "sessao.json").exists())
    }

    @Test fun adicaoPersisteMasRemocaoOuDesativacaoSoForaDaSessao() {
        val c = controle()
        val arq = File(pasta, "lista.json")
        val dominio = ItemLista(TipoItem.DOMINIO, "b.com")
        val pacote = ItemLista(TipoItem.PACOTE_ANDROID, "br.foco.alvo")
        assertNull(c.editarLista { it.comGrupoAtivo("g", false) })
        assertFalse(c.lista().bloqueia("a.com"))
        assertNull(c.editarLista { it.comGrupoAtivo("g", true) })
        assertTrue(c.iniciar(Duration.ofMinutes(5)).aceita)
        assertNull(c.adicionarItem(dominio))
        assertNull(c.adicionarItem(pacote))
        assertTrue(c.lista().bloqueia("b.com"))
        assertTrue(controle().lista().bloqueiaPacote("br.foco.alvo"))
        val antes = arq.readText()
        assertNotNull(c.editarLista { it.semDominio("b.com") })
        assertNotNull(c.editarLista { it.comGrupoAtivo("g", false) })
        assertEquals(antes, arq.readText())
        avancar(Duration.ofMinutes(6))
        assertNull(c.editarLista { it.semDominio("b.com").comGrupoAtivo("g", false) })
        assertFalse(c.lista().bloqueia("a.com"))
        assertFalse(controle().lista().bloqueia("b.com"))
        assertTrue(c.lista().bloqueiaPacote("br.foco.alvo"))
    }

    @Test
    fun iniciarGravaOEstadoNaHora() {
        val c = controle()
        assertTrue(c.iniciar(Duration.ofMinutes(30)).aceita)
        assertTrue(File(pasta, "sessao.json").exists())
        assertTrue(c.bloqueioAtivo)
        assertEquals(t0.plusSeconds(1800), c.fimUtc)
    }

    @Test
    fun recusaDuracaoForaDosLimitesEJaExisteSessaoAtiva() {
        val c = controle()
        assertEquals("muito_curta", c.iniciar(Duration.ofMinutes(4)).motivo)
        assertEquals("muito_longa", c.iniciar(Duration.ofHours(13)).motivo)
        assertTrue(c.iniciar(Duration.ofMinutes(30)).aceita)
        val segunda = c.iniciar(Duration.ofMinutes(60))
        assertFalse(segunda.aceita); assertEquals("ja_ativa", segunda.motivo)
        assertEquals(t0.plusSeconds(1800), c.fimUtc)
    }

    @Test
    fun gravaOEstadoACadaUmMinutoNaoAntes() {
        val c = controle()
        c.iniciar(Duration.ofMinutes(30))
        fun ultimoGravado() = EstadoSessao.deJson(File(pasta, "sessao.json").readText()).ultimoHorarioUtc
        assertEquals(t0, ultimoGravado())
        avancar(Duration.ofSeconds(30)); c.tick()
        assertEquals("antes de 1 min não regrava", t0, ultimoGravado())
        avancar(Duration.ofSeconds(31)); c.tick()
        assertEquals(t0.plusSeconds(61), ultimoGravado())
    }

    @Test
    fun reiniciarSemInternetDepoisDeGravacoesNaoTrazASessaoInteiraDeVolta() {
        val c = controle()
        c.iniciar(Duration.ofMinutes(30))
        repeat(20) { avancar(Duration.ofMinutes(1)); c.tick() } // 20 min com gravação por minuto
        val c2 = reiniciar(fora = Duration.ofMinutes(1), comRede = false)
        assertTrue(c2.sessao!!.provisoria)
        val restante = c2.sessao!!.tempoRestante
        assertTrue("restante $restante deve ser ~10 min, nunca ~30", restante <= Duration.ofMinutes(11) && restante >= Duration.ofMinutes(9))
    }

    @Test
    fun onDestroyGravaAgoraSemEsperarUmMinuto() {
        val c = controle()
        c.iniciar(Duration.ofMinutes(30))
        avancar(Duration.ofSeconds(20))
        c.gravarAgora()
        assertEquals(t0.plusSeconds(20), EstadoSessao.deJson(File(pasta, "sessao.json").readText()).ultimoHorarioUtc)
    }

    @Test
    fun sessaoProvisoriaSeRessincronizaQuandoARedeAparece() {
        val c = controle()
        c.iniciar(Duration.ofMinutes(30))
        avancar(Duration.ofMinutes(5)); c.tick()
        val c2 = reiniciar(fora = Duration.ofMinutes(5), comRede = false)
        assertTrue(c2.sessao!!.provisoria)
        avancar(Duration.ofSeconds(31)); c2.tick()
        assertTrue("sem rede, o controle pede para buscar a hora", pedidosDeRede >= 1)
        assertTrue(c2.sessao!!.provisoria)
        rede.hora = sistema.agoraUtc // a rede voltou (o cache do relógio de rede foi atualizado)
        c2.tick()
        assertFalse(c2.sessao!!.provisoria)
        assertTrue(c2.sessao!!.tempoRestante <= Duration.ofMinutes(20)) // rede nunca alonga
    }

    @Test
    fun sessaoIniciadaSemRedeRefazOFimQuandoARedeAparece() {
        rede.hora = null
        sistema.agoraUtc = t0.minusSeconds(3600) // relógio do sistema atrasado 1 h
        val c = controle()
        c.iniciar(Duration.ofMinutes(30))
        assertTrue(c.sessao!!.iniciadaSemRede)
        rede.hora = t0
        c.tick()
        assertFalse(c.sessao!!.iniciadaSemRede)
        assertEquals(t0.plus(c.sessao!!.tempoRestante), c.fimUtc)
    }

    @Test
    fun sessaoJsonIlegivelBloqueiaNoMaximo12HorasDepoisDaUltimaGravacao() {
        val arq = File(pasta, "sessao.json").apply { writeText("{ lixo") }
        arq.setLastModified(t0.toEpochMilli())
        sistema.agoraUtc = t0.plus(Duration.ofHours(1)); rede.hora = sistema.agoraUtc
        val c = controle(); c.carregar()
        assertTrue(c.corrompida)
        assertTrue("bloqueia: ilegível não solta o bloqueio", c.bloqueioAtivo)
        assertEquals(t0.plus(Duration.ofHours(12)), c.fimUtc)
        assertTrue(logs.any { it.contains("ilegível") })
        // 12 h depois da última gravação: solta (nunca trava para sempre)
        sistema.agoraUtc = t0.plus(Duration.ofHours(12)).plusSeconds(1); rede.hora = sistema.agoraUtc
        assertFalse(c.bloqueioAtivo)
    }

    @Test
    fun semArquivoNaoHaBloqueio() {
        val c = controle(); c.carregar()
        assertFalse(c.bloqueioAtivo); assertNull(c.fimUtc); assertFalse(c.corrompida)
    }

    @Test
    fun depoisDoFimODesbloqueioEAutomatico() {
        val c = controle()
        c.iniciar(Duration.ofMinutes(5))
        avancar(Duration.ofMinutes(4)); assertTrue(c.bloqueioAtivo)
        avancar(Duration.ofMinutes(2)); assertFalse(c.bloqueioAtivo)
    }

    @Test
    fun listaVemDoArquivoERecarregaQuandoMuda() {
        val c = controle()
        assertTrue(c.lista().bloqueia("a.com"))
        assertFalse(c.lista().bloqueia("b.com"))
        val repo = RepositorioLista(File(pasta, "lista.json"))
        repo.salvar(listaBase.comItem(ItemLista.criar(TipoItem.DOMINIO, "b.com")!!))
        File(pasta, "lista.json").setLastModified(System.currentTimeMillis() + 5_000)
        assertTrue(c.lista().bloqueia("b.com"))
    }
}

class ContagemDeCasosTeste {
    @Test
    fun arquivosCompartilhadosTemOsCasosEsperados() {
        val lista = Especificacao.lista()
        assertEquals(29, lista.getJSONArray("normalizacao").length())
        assertEquals(7, lista.getJSONArray("processos").length())
        assertEquals(7, lista.getJSONArray("pacotes").length())
        assertEquals(34, lista.getJSONArray("edicao").length())
        assertEquals(26, Especificacao.sessao().getJSONArray("casos").length())
    }
}

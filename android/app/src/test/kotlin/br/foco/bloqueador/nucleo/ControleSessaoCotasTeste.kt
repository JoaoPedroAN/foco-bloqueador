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
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder

class ControleSessaoCotasTeste {
    @get:Rule val pasta = TemporaryFolder()
    private val t0 = Instant.parse("2026-12-23T15:00:00Z")
    private var mono = MonotonicoFalso(Duration.ofHours(2))
    private val sistema = SistemaFalso(t0)
    private val rede = RedeFalsa(t0)
    private val pornoExternos = setOf("porno-lista-teste.com")
    private var expiracoes = 0
    private var pedidosRede = 0

    private fun avancar(d: Duration) {
        mono.avancar(d)
        sistema.agoraUtc += d
        rede.hora = rede.hora?.plus(d)
    }

    private fun criarControle() = ControleSessao(
        pasta = pasta.root,
        relogios = Relogios(mono, sistema, rede),
        limites = Limites.Producao,
        listaPadrao = { ListaPadrao.carregar(dev = false) },
        log = {},
        atualizarRede = { pedidosRede++ },
        dominiosPornoExternos = { pornoExternos },
        aoExpirarCota = { expiracoes++ },
        zonaFornecida = { ZoneOffset.ofHours(-3) },
    )

    @Test
    fun cicloCompletoDeCotaComTickCheckpointExpiracaoECallback() {
        val c = criarControle()
        assertNull(c.salvarCotas(listOf(RegraCota(TipoAlvoCota.GRUPO, "instagram", 1))))
        assertTrue(c.iniciar(Duration.ofMinutes(30)).aceita)
        assertTrue(c.bloqueioAtivo)

        // Bloqueado antes de ativar cota.
        assertFalse(c.excecoesCotaAtivas().permiteDominio("www.instagram.com"))
        assertFalse(c.excecoesCotaAtivas().permitePacote("com.instagram.android"))

        // Cota disponível para app e domínio do grupo, mas NUNCA para Configurações ou pornografia.
        val disponivelApp = c.cotaDisponivelPara("com.instagram.android", null)
        assertNotNull(disponivelApp)
        assertEquals(60L, disponivelApp!!.restanteSegundos)
        assertNotNull(c.cotaDisponivelPara(null, "m.instagram.com"))
        assertNull(c.cotaDisponivelPara("com.android.settings", null))
        assertNull(c.cotaDisponivelPara("com.samsung.android.lool", null))
        assertNull(c.cotaDisponivelPara("com.pornhub.app", null))
        assertNull(c.cotaDisponivelPara(null, "pornhub.com"))
        assertNull(c.cotaDisponivelPara(null, "www.google.com"))
        assertNull(c.cotaDisponivelPara(null, "porno-lista-teste.com"))

        // Ativa cota sob demanda.
        assertNull(c.ativarCota(TipoAlvoCota.GRUPO, "instagram"))
        assertTrue(c.excecoesCotaAtivas().permiteDominio("www.instagram.com"))
        assertTrue(c.excecoesCotaAtivas().permiteDominio("cdninstagram.com"))
        assertTrue(c.excecoesCotaAtivas().permitePacote("com.instagram.android"))
        assertFalse(c.excecoesCotaAtivas().permiteDominio("youtube.com"))
        assertEquals("01:00", c.resumoNotificacaoCotaAtiva())

        // Estado da notificação inclui cota ativa.
        val vpn = EstadoReconexaoVpn().apply { aoAbrirTunel() }
        assertEquals("Sessão até 12:30 · Cota em uso: 01:00", vpn.textoNotificacao("12:30", c.resumoNotificacaoCotaAtiva()))

        // Avança 20 s -> checkpoint gravado, 40 s restantes.
        avancar(Duration.ofSeconds(20))
        c.tick(telaInterativa = true)
        assertEquals("00:40", c.resumoNotificacaoCotaAtiva())
        assertTrue(File(pasta.root, "cotas.json").isFile)

        // Tela apagada auto-pausa e preserva os 40 s.
        c.tick(telaInterativa = false)
        assertNull(c.resumoNotificacaoCotaAtiva())
        assertFalse(c.excecoesCotaAtivas().permiteDominio("instagram.com"))
        avancar(Duration.ofSeconds(30))
        c.tick(telaInterativa = false)
        assertEquals(40L, c.cotaDisponivelPara("com.instagram.android", null)!!.restanteSegundos)

        // Retoma e esgota os 40 s restantes -> dispara callback de reavaliação imediata.
        assertNull(c.ativarCota(TipoAlvoCota.GRUPO, "instagram"))
        val antes = expiracoes
        avancar(Duration.ofSeconds(40))
        c.tick(telaInterativa = true)
        assertTrue("callback aoExpirarCota deve disparar ao zerar", expiracoes > antes)
        assertFalse(c.excecoesCotaAtivas().permiteDominio("instagram.com"))
        assertFalse(c.excecoesCotaAtivas().permitePacote("com.instagram.android"))
        assertEquals(0L, c.cotaDisponivelPara("com.instagram.android", null)!!.restanteSegundos)
        assertNotNull(c.ativarCota(TipoAlvoCota.GRUPO, "instagram"))
    }

    @Test
    fun naoPermiteCriarOuAumentarCotaDuranteSessaoMasPermiteReduzirERemover() {
        val c = criarControle()
        assertNull(c.salvarCotas(listOf(RegraCota(TipoAlvoCota.GRUPO, "instagram", 10))))
        assertTrue(c.iniciar(Duration.ofMinutes(20)).aceita)

        assertNotNull(
            c.salvarCotas(
                listOf(
                    RegraCota(TipoAlvoCota.GRUPO, "instagram", 10),
                    RegraCota(TipoAlvoCota.GRUPO, "youtube", 5),
                ),
            ),
        )
        assertNotNull(c.salvarCotas(listOf(RegraCota(TipoAlvoCota.GRUPO, "instagram", 15))))
        assertNull(c.salvarCotas(listOf(RegraCota(TipoAlvoCota.GRUPO, "instagram", 5))))
        assertEquals(5, c.cotasResumo().single().minutosDiarios)
        assertNull(c.salvarCotas(emptyList()))
        assertTrue(c.cotasResumo().isEmpty())
    }

    @Test
    fun pornografiaSempreRecusadaNoControle() {
        val c = criarControle()
        assertNotNull(c.salvarCotas(listOf(RegraCota(TipoAlvoCota.GRUPO, "pornografia", 10))))
        assertNotNull(c.salvarCotas(listOf(RegraCota(TipoAlvoCota.DOMINIO, "pornhub.com", 10))))
        assertNotNull(c.salvarCotas(listOf(RegraCota(TipoAlvoCota.DOMINIO, "www.google.com", 10))))
        assertNotNull(c.salvarCotas(listOf(RegraCota(TipoAlvoCota.DOMINIO, "porno-lista-teste.com", 10))))
        assertTrue(c.cotasResumo().isEmpty())
    }

    @Test
    fun resumoNoSegundoDaExpiracaoAntesDeTickDisparaCallbackEPersisteDisco() {
        val c = criarControle()
        assertNull(c.salvarCotas(listOf(RegraCota(TipoAlvoCota.GRUPO, "instagram", 1))))
        assertTrue(c.iniciar(Duration.ofMinutes(20)).aceita)
        assertNull(c.ativarCota(TipoAlvoCota.GRUPO, "instagram"))

        val antes = expiracoes
        avancar(Duration.ofSeconds(60))
        // UI/Notificação consulta cotasResumo() ANTES de tick().
        val resumo = c.cotasResumo().single()
        assertFalse(resumo.emUso)
        assertEquals(60L, resumo.consumidoSegundos)
        assertEquals(0L, resumo.restanteSegundos)
        assertTrue("aoExpirarCota deve disparar mesmo quando cotasResumo() roda antes de tick()", expiracoes > antes)

        // Persiste imediatamente em cotas.json sem depender do tick seguinte.
        val salvo = RepositorioCotas(File(pasta.root, "cotas.json"))
            .carregar(ListaPadrao.carregar(dev = false), pornoExternos)
        assertEquals(60L, salvo.dia?.consumidoSegundos?.get("grupo:instagram"))
        assertTrue(salvo.dia?.ativos.orEmpty().isEmpty())
    }

    @Test
    fun religarTelaAposAutoPausaDisparaReavaliacaoImediata() {
        val c = criarControle()
        assertNull(c.salvarCotas(listOf(RegraCota(TipoAlvoCota.GRUPO, "instagram", 5))))
        assertTrue(c.iniciar(Duration.ofMinutes(20)).aceita)
        assertNull(c.ativarCota(TipoAlvoCota.GRUPO, "instagram"))

        avancar(Duration.ofSeconds(10))
        c.tick(telaInterativa = true)
        val antesDesligar = expiracoes
        c.tick(telaInterativa = false)
        assertFalse(c.excecoesCotaAtivas().permitePacote("com.instagram.android"))
        assertEquals("não precisa disparar com a tela ainda apagada", antesDesligar, expiracoes)

        avancar(Duration.ofSeconds(15))
        c.tick(telaInterativa = true)
        assertTrue("ao religar tela após auto-pausa, deve disparar reavaliação da acessibilidade", expiracoes > antesDesligar)
    }

    @Test
    fun bootOfflineEmAgendaSemSessaoManualRebuscaHoraRedeParaResetDiario() {
        val c1 = criarControle()
        // Cria cota fora do bloqueio; em seguida ativa agenda 11:00-18:00 (t0 = 12:00 UTC-3).
        assertNull(c1.salvarCotas(listOf(RegraCota(TipoAlvoCota.GRUPO, "instagram", 1))))
        assertTrue(c1.salvarAgenda(listOf(Horario((1..7).toSet(), 660, 1080, true))))
        assertTrue(c1.janelaAtiva)
        assertNull(c1.ativarCota(TipoAlvoCota.GRUPO, "instagram"))
        avancar(Duration.ofSeconds(60))
        c1.tick(telaInterativa = true)
        assertEquals(0L, c1.cotasResumo().single().restanteSegundos)

        // Simula reboot offline no dia seguinte (2026-12-24 15:00Z = 12:00 UTC-3) durante a janela agendada.
        val diaSeguinte = Instant.parse("2026-12-24T15:00:00Z")
        sistema.agoraUtc = diaSeguinte
        rede.hora = null
        mono = MonotonicoFalso(Duration.ofSeconds(5))
        pedidosRede = 0
        val c2 = criarControle().also { it.carregar() }
        assertTrue(c2.janelaAtiva)
        assertFalse(c2.manualAtiva)
        assertEquals(0L, c2.cotasResumo().single().restanteSegundos)

        // tick() deve pedir atualização da hora de rede para cota sem rede no dia.
        c2.tick(telaInterativa = true)
        assertTrue("tick deve solicitar hora da rede para cotas após boot offline", pedidosRede >= 1)

        // Quando a rede confirma o dia seguinte, o saldo reinicia automaticamente.
        rede.hora = diaSeguinte.plusSeconds(1)
        mono.avancar(Duration.ofSeconds(1))
        c2.tick(telaInterativa = true)
        assertEquals(60L, c2.cotasResumo().single().restanteSegundos)
    }

    @Test
    fun cotaDePacoteTambemEOfertadaParaDominioDaMesmaFamilia() {
        val c = criarControle()
        assertNull(c.salvarCotas(listOf(RegraCota(TipoAlvoCota.PACOTE, "com.instagram.android", 10))))
        assertTrue(c.iniciar(Duration.ofMinutes(20)).aceita)
        val encontrada = c.cotaDisponivelPara(null, "m.instagram.com")
        assertNotNull("cota de pacote com.instagram.android deve cobrir m.instagram.com na BloqueioActivity", encontrada)
        assertEquals("pacote:com.instagram.android", encontrada!!.chave)
    }
}

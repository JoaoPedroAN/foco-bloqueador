package br.foco.bloqueador.nucleo

import java.nio.file.Files
import java.time.Duration
import java.time.Instant
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/** A03: a decisão "este app deve ser fechado agora?" (sem Android), com sessão e lista reais em arquivos temporários. */
class DecisorDeAppsTeste {
    private val t0 = Instant.parse("2026-12-20T10:00:00Z")
    private val pasta = Files.createTempDirectory("foco-decisor").toFile()
    private val mono = MonotonicoFalso(Duration.ofHours(10))
    private val sistema = SistemaFalso(t0)
    private val rede = RedeFalsa(t0)
    private val lista = ListaBloqueio.deJson(
        """{"grupos":[{"id":"g","ativo":true,"dominios":["a.com"],"pacotesAndroid":["com.instagram.android","br.foco.alvo"]}]}""",
    )
    private val controle = ControleSessao(pasta, Relogios(mono, sistema, rede), Limites.Producao, { lista }, {})
    private val decisor = DecisorDeApps(controle, ignorados = setOf("br.foco.bloqueador", "com.android.systemui"))

    private fun avancar(d: Duration) { mono.avancar(d); sistema.agoraUtc += d; rede.hora = rede.hora?.plus(d) }

    @Test
    fun semSessaoNadaEBloqueado() {
        assertEquals(AcaoApp.Nada, decisor.aoAbrirJanela("com.instagram.android"))
    }

    @Test
    fun comSessaoAppDaListaEBloqueadoComOFimDaSessao() {
        controle.iniciar(Duration.ofMinutes(30))
        val acao = decisor.aoAbrirJanela("com.instagram.android")
        assertTrue(acao is AcaoApp.Bloquear)
        assertEquals(t0.plusSeconds(1800), (acao as AcaoApp.Bloquear).ate)
    }

    @Test
    fun comSessaoAppForaDaListaAbreNormal() {
        controle.iniciar(Duration.ofMinutes(30))
        assertEquals(AcaoApp.Nada, decisor.aoAbrirJanela("com.android.chrome"))
        assertEquals(AcaoApp.Nada, decisor.aoAbrirJanela("com.instagram.androidextra")) // só o nome exato do pacote
    }

    @Test
    fun nomeDePacoteComEspacosEReconhecidoMasMaiusculasNao() {
        // Nomes de pacote do Android diferem por maiúsculas (a especificação só tira os espaços das pontas).
        controle.iniciar(Duration.ofMinutes(30))
        assertTrue(decisor.aoAbrirJanela("  br.foco.alvo ") is AcaoApp.Bloquear)
        assertEquals(AcaoApp.Nada, decisor.aoAbrirJanela("Br.Foco.Alvo"))
    }

    @Test
    fun nuloEVazioNaoFazemNada() {
        controle.iniciar(Duration.ofMinutes(30))
        assertEquals(AcaoApp.Nada, decisor.aoAbrirJanela(null))
        assertEquals(AcaoApp.Nada, decisor.aoAbrirJanela(""))
        assertEquals(AcaoApp.Nada, decisor.aoAbrirJanela("   "))
    }

    @Test
    fun oProprioAppEOSistemaNuncaSaoBloqueadosMesmoNaLista() {
        val comProprio = ListaBloqueio.deJson(
            """{"grupos":[{"id":"g","ativo":true,"pacotesAndroid":["br.foco.bloqueador","com.android.systemui","com.instagram.android"]}]}""",
        )
        val c = ControleSessao(pasta, Relogios(mono, sistema, rede), Limites.Producao, { comProprio }, {})
        val d = DecisorDeApps(c, setOf("br.foco.bloqueador", "com.android.systemui"))
        c.iniciar(Duration.ofMinutes(30))
        assertEquals(AcaoApp.Nada, d.aoAbrirJanela("br.foco.bloqueador"))
        assertEquals(AcaoApp.Nada, d.aoAbrirJanela("com.android.systemui"))
        assertTrue(d.aoAbrirJanela("com.instagram.android") is AcaoApp.Bloquear)
    }

    @Test
    fun configuracoesTelefoneEEmergenciaContinuamAcessiveisMesmoNaLista() {
        controle.iniciar(Duration.ofMinutes(30))
        val essenciais = listOf("com.android.settings", "com.android.phone", "com.android.emergency",
            "com.google.android.dialer", "com.samsung.android.dialer", "com.android.permissioncontroller")
        val alterada = essenciais.fold(lista) { l, p -> l.comItem(ItemLista.criar(TipoItem.PACOTE_ANDROID, p)!!) }
        RepositorioLista(java.io.File(pasta, "lista.json")).salvar(alterada)
        essenciais.forEach { assertEquals(it, AcaoApp.Nada, decisor.aoAbrirJanela(it)) }
    }

    @Test
    fun depoisDoFimDaSessaoOAppAbre() {
        controle.iniciar(Duration.ofMinutes(30))
        avancar(Duration.ofMinutes(29))
        assertTrue(decisor.aoAbrirJanela("br.foco.alvo") is AcaoApp.Bloquear)
        avancar(Duration.ofMinutes(2))
        assertEquals(AcaoApp.Nada, decisor.aoAbrirJanela("br.foco.alvo"))
    }

    @Test
    fun pacoteAdicionadoNaListaDuranteASessaoVale() {
        controle.iniciar(Duration.ofMinutes(30))
        assertEquals(AcaoApp.Nada, decisor.aoAbrirJanela("org.telegram.messenger"))
        RepositorioLista(java.io.File(pasta, "lista.json")).salvar(lista.comItem(ItemLista.criar(TipoItem.PACOTE_ANDROID, "org.telegram.messenger")!!))
        java.io.File(pasta, "lista.json").setLastModified(System.currentTimeMillis() + 5000) // garante que a mudança seja notada
        assertTrue(decisor.aoAbrirJanela("org.telegram.messenger") is AcaoApp.Bloquear)
    }

    @Test
    fun sessaoIlegivelContinuaBloqueandoApps() {
        controle.iniciar(Duration.ofMinutes(30))
        java.io.File(pasta, "sessao.json").apply { writeText("{ isso não é json"); setLastModified(t0.toEpochMilli()) }
        val reiniciado = ControleSessao(pasta, Relogios(MonotonicoFalso(Duration.ofSeconds(2)), sistema, rede), Limites.Producao, { lista }, {})
        reiniciado.carregar()
        val d = DecisorDeApps(reiniciado, setOf("br.foco.bloqueador"))
        assertTrue(d.aoAbrirJanela("br.foco.alvo") is AcaoApp.Bloquear)
    }

    @Test
    fun eventosRepetidosDoMesmoPacoteEmJanelaCurtaNaoRelancamBloqueio() {
        controle.iniciar(Duration.ofMinutes(30))
        var agoraMs = 1000L
        val d = DecisorDeApps(
            controle,
            ignorados = setOf("br.foco.bloqueador"),
            pacoteProprio = "br.foco.bloqueador",
            janelaDeduplicacaoMs = 300L,
            agoraMs = { agoraMs },
        )
        assertTrue(d.aoAbrirJanela("br.foco.alvo") is AcaoApp.Bloquear)
        agoraMs = 1110L
        assertEquals(AcaoApp.Nada, d.aoAbrirJanela("br.foco.alvo"))
        agoraMs = 1120L
        assertEquals(AcaoApp.Nada, d.aoAbrirJanela("br.foco.bloqueador"))
        agoraMs = 1150L
        assertEquals(AcaoApp.Nada, d.aoAbrirJanela("br.foco.alvo"))
        agoraMs = 1301L
        assertTrue(d.aoAbrirJanela("br.foco.alvo") is AcaoApp.Bloquear)
        agoraMs = 1350L
        assertEquals(AcaoApp.Nada, d.aoAbrirJanela("com.android.chrome"))
        agoraMs = 1360L
        assertTrue(d.aoAbrirJanela("br.foco.alvo") is AcaoApp.Bloquear)
    }

    @Test
    fun cotaAtivaLiberaAppERebloqueiaImediatamenteAoPausarIgnorandoDeduplicacao() {
        val listaProd = ListaPadrao.carregar(dev = false)
        val c = ControleSessao(pasta, Relogios(mono, sistema, rede), Limites.Producao, { listaProd }, {})
        assertEquals(null, c.salvarCotas(listOf(RegraCota(TipoAlvoCota.GRUPO, "instagram", 10))))
        var agoraMs = 1000L
        val d = DecisorDeApps(c, ignorados = setOf("br.foco.bloqueador"), janelaDeduplicacaoMs = 300L, agoraMs = { agoraMs })

        assertTrue(c.iniciar(Duration.ofMinutes(30)).aceita)
        assertTrue(d.aoAbrirJanela("com.instagram.android") is AcaoApp.Bloquear)

        assertEquals(null, c.ativarCota(TipoAlvoCota.GRUPO, "instagram"))
        agoraMs = 1050L
        assertEquals(AcaoApp.Nada, d.aoAbrirJanela("com.instagram.android"))

        assertEquals(null, c.pausarCota(TipoAlvoCota.GRUPO, "instagram"))
        agoraMs = 1100L
        assertTrue(d.aoAbrirJanela("com.instagram.android", ignorarDeduplicacao = true) is AcaoApp.Bloquear)
    }

    @Test
    fun appAdultoNaListaSempreEBloqueado() {
        val comAdulto = ListaBloqueio.deJson(
            """{"grupos":[{"id":"g","ativo":true,"pacotesAndroid":["com.pornhub.app"]}]}""",
        )
        val c = ControleSessao(pasta, Relogios(mono, sistema, rede), Limites.Producao, { comAdulto }, {})
        val d = DecisorDeApps(c, ignorados = setOf("br.foco.bloqueador"))
        assertTrue(c.iniciar(Duration.ofMinutes(30)).aceita)
        assertTrue(d.aoAbrirJanela("com.pornhub.app") is AcaoApp.Bloquear)
    }
}

package br.foco.bloqueador.nucleo

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

private class NoFalso(
    override val texto: String? = null,
    override val viewId: String = "",
    override val paneTitle: String? = null,
    override val visivel: Boolean = true,
    override val senha: Boolean = false,
    override val editavel: Boolean = false,
    override val clicavel: Boolean = false,
    override val ehCabecalho: Boolean = false,
    override val ehColecao: Boolean = false,
    private val filhosLista: List<NoFalso> = emptyList(),
    private val aoLer: () -> Unit = {},
) : NoTela {
    override val quantidadeFilhos: Int get() = filhosLista.size
    override fun filho(indice: Int): NoTela? {
        aoLer()
        return filhosLista.getOrNull(indice)
    }
}

class ExtratorEReconexaoTeste {
    private val settings = "com.android.settings"
    private val extrator = ExtratorConfiguracoes(DecisorDeConfiguracoes("br.foco.bloqueador.dev", "Foco (dev)"))

    @Test fun recusaPaneTitleDeNoArbitrario() {
        val raiz = NoFalso(
            filhosLista = listOf(
                NoFalso(viewId = "action_bar", filhosLista = listOf(NoFalso(viewId = "action_bar_title", texto = "Display"))),
                NoFalso(paneTitle = "VPN", texto = "Atalho"),
            ),
        )
        assertFalse(extrator.telaSensivel({ true }, settings, null, null, raiz))
    }

    @Test fun recusaTituloIncidentalECabecalhoSecundarioHomonimo() {
        val raizCompose = NoFalso(
            filhosLista = listOf(
                NoFalso(texto = "Network & internet", ehCabecalho = true),
                NoFalso(texto = "Internet", clicavel = true),
                NoFalso(texto = "VPN", ehCabecalho = true),
                NoFalso(texto = "Private DNS", ehCabecalho = true),
            ),
        )
        assertFalse(extrator.telaSensivel({ true }, settings, "com.android.settings.spa.SpaActivity", null, raizCompose))
    }

    @Test fun recusaIdentidadeSecundariaEmAppInfoDeOutroApp() {
        val raizComposeOutroApp = NoFalso(
            filhosLista = listOf(
                NoFalso(texto = "App info", ehCabecalho = true),
                NoFalso(texto = "Chrome"),
                NoFalso(texto = "Uninstall", clicavel = true),
                NoFalso(texto = "Force stop", clicavel = true),
                NoFalso(
                    ehColecao = true,
                    filhosLista = listOf(
                        NoFalso(texto = "Foco (dev)", clicavel = true),
                        NoFalso(texto = "br.foco.bloqueador.dev"),
                    ),
                ),
            ),
        )
        assertFalse(extrator.telaSensivel({ true }, settings, "com.android.settings.spa.SpaActivity", null, raizComposeOutroApp))

        val raizXmlOutroApp = NoFalso(
            filhosLista = listOf(
                NoFalso(viewId = "action_bar_title", texto = "Informações do app"),
                NoFalso(viewId = "entity_header_title", texto = "Chrome"),
                NoFalso(texto = "Foco (dev)"),
            ),
        )
        assertFalse(extrator.telaSensivel({ true }, settings, null, null, raizXmlOutroApp))
    }

    @Test fun bloqueiaAppInfoDoFocoEmComposeSpaActivity() {
        val raizFocoSpa = NoFalso(
            filhosLista = listOf(
                NoFalso(texto = "App info", ehCabecalho = true),
                NoFalso(texto = "Foco (dev)"),
                NoFalso(texto = "Uninstall", clicavel = true),
                NoFalso(texto = "Force stop", clicavel = true),
            ),
        )
        assertTrue(extrator.telaSensivel({ true }, settings, "com.android.settings.spa.SpaActivity", null, raizFocoSpa))
        assertFalse(extrator.telaSensivel({ false }, settings, "com.android.settings.spa.SpaActivity", null, raizFocoSpa))
    }

    @Test fun ignoraBarraXmlVaziaEBloqueiaSpaComToolbarXmlECorpoCompose() {
        val barraVazia = NoFalso(
            filhosLista = listOf(
                NoFalso(viewId = "collapsing_toolbar"),
                NoFalso(texto = "App info", ehCabecalho = true),
                NoFalso(texto = "Foco (dev)"),
                NoFalso(texto = "Force stop", clicavel = true),
            ),
        )
        assertTrue(extrator.telaSensivel({ true }, settings, "com.android.settings.spa.SpaActivity", null, barraVazia))

        val hibrida = NoFalso(
            filhosLista = listOf(
                NoFalso(viewId = "action_bar", filhosLista = listOf(NoFalso(viewId = "action_bar_title", texto = "App info"))),
                NoFalso(texto = "Foco (dev)"),
                NoFalso(texto = "Force stop", clicavel = true),
            ),
        )
        assertTrue(extrator.telaSensivel({ true }, settings, "com.android.settings.spa.SpaActivity", null, hibrida))

        val lazyColumnFoco = NoFalso(
            filhosLista = listOf(
                NoFalso(texto = "App info"),
                NoFalso(
                    ehColecao = true,
                    filhosLista = listOf(
                        NoFalso(texto = "Foco (dev)"),
                        NoFalso(texto = "Uninstall", clicavel = true),
                    ),
                ),
            ),
        )
        assertTrue(extrator.telaSensivel({ true }, settings, "com.android.settings.spa.SpaActivity", null, lazyColumnFoco))
    }

    @Test fun textoSecundarioAntesDeBotoesNaoSubstituiNomeNoCabecalho() {
        listOf(false, true).forEach { emColecao ->
            val raiz = NoFalso(filhosLista = listOf(
                NoFalso(texto = "App info", ehCabecalho = true),
                NoFalso(ehColecao = emColecao, filhosLista = listOf(
                    NoFalso(texto = "Chrome"),
                    NoFalso(texto = "Foco (dev)"),
                    NoFalso(texto = "br.foco.bloqueador.dev"),
                    NoFalso(texto = "Force stop", clicavel = true),
                )),
            ))
            assertFalse(extrator.telaSensivel({ true }, settings, "com.android.settings.spa.SpaActivity", null, raiz))
        }
    }

    @Test fun dialogoSemIdentidadeAposPerdaDaRaizNaoHerdaraIdentidadeDoFoco() {
        val appInfoFoco = NoFalso(filhosLista = listOf(NoFalso(texto = "App info"), NoFalso(texto = "Foco (dev)")))
        val dialogo = NoFalso(filhosLista = listOf(NoFalso(viewId = "alertTitle", texto = "Force stop?")))
        assertTrue(extrator.telaSensivel({ true }, settings, "com.android.settings.spa.SpaActivity", null, appInfoFoco))
        assertFalse(extrator.telaSensivel({ true }, settings, null, null) { null })
        assertFalse(extrator.telaSensivel({ true }, settings, "android.app.AlertDialog", "Force stop?", dialogo))
    }

    @Test fun dnsEstritoImpedeTunelSemEncerrarSessaoEPermiteRetomarEmModoAutomatico() {
        val estado = EstadoReconexaoVpn()
        estado.aoAbrirTunel()
        val restrito = estado.avaliar(true, 1_000L, true, dnsEstrito = true)
        assertTrue(restrito.fecharTunel)
        assertFalse(restrito.tentarReligar)
        assertFalse(restrito.encerrar)
        assertTrue(estado.textoNotificacao("14:30").contains("DNS particular"))
        estado.aoFecharTunel()
        assertFalse(estado.avaliar(true, 2_000L, true, dnsEstrito = true).tentarReligar)
        assertTrue(estado.avaliar(true, 3_000L, true, dnsEstrito = false).tentarReligar)
    }

    @Test fun naoLeArvoreDeConfiguracoesForaDaSessao() {
        var leituras = 0
        val raiz = NoFalso(
            filhosLista = listOf(
                NoFalso(viewId = "action_bar_title", texto = "VPN", aoLer = { leituras++ }),
            ),
            aoLer = { leituras++ },
        )
        assertFalse(extrator.telaSensivel({ false }, settings, null, "VPN") { leituras++; raiz })
        assertEquals(0, leituras)
    }

    @Test fun dialogoForcarParadaExigeIdentidadeDoFocoNaPropriaJanela() {
        val dialogo = NoFalso(
            filhosLista = listOf(
                NoFalso(viewId = "alertTitle", texto = "Force stop?"),
                NoFalso(texto = "If you force stop an app, it may misbehave."),
            ),
        )
        val appInfoFoco = NoFalso(
            filhosLista = listOf(
                NoFalso(texto = "App info", ehCabecalho = true),
                NoFalso(texto = "Foco (dev)"),
            ),
        )
        val appInfoChrome = NoFalso(
            filhosLista = listOf(
                NoFalso(texto = "App info", ehCabecalho = true),
                NoFalso(texto = "Chrome"),
            ),
        )
        val controle = ExtratorConfiguracoes(DecisorDeConfiguracoes("br.foco.bloqueador.dev", "Foco (dev)"))
        assertFalse(controle.telaSensivel({ true }, settings, "androidx.appcompat.app.AlertDialog", "Force stop?", dialogo))
        assertTrue(controle.telaSensivel({ true }, settings, "com.android.settings.spa.SpaActivity", null, appInfoFoco))
        assertFalse(controle.telaSensivel({ true }, settings, "androidx.appcompat.app.AlertDialog", "Force stop?", dialogo))
        val dialogoDoFoco = NoFalso(filhosLista = listOf(
            NoFalso(viewId = "alertTitle", texto = "Force stop?"),
            NoFalso(viewId = "entity_header_title", texto = "Foco (dev)"),
        ))
        assertTrue(controle.telaSensivel({ true }, settings, "androidx.appcompat.app.AlertDialog", "Force stop?", dialogoDoFoco))
        assertFalse(controle.telaSensivel({ true }, settings, "com.android.settings.spa.SpaActivity", null, appInfoChrome))
        assertFalse(controle.telaSensivel({ true }, settings, "androidx.appcompat.app.AlertDialog", "Force stop?", dialogo))
    }

    @Test fun revogacaoComConsentimentoPreservaSessaoEReconecta() {
        val estado = EstadoReconexaoVpn()
        estado.aoAbrirTunel()
        assertEquals("Sessão até 14:30", estado.textoNotificacao("14:30"))

        estado.aoRevogar()
        val passo = estado.avaliar(sessaoAtiva = true, agoraMs = 1_000L, temConsentimento = true)
        assertTrue(passo.fecharTunel)
        assertTrue(passo.gravarSessao)
        assertTrue(passo.tentarReligar)
        assertFalse(passo.encerrar)

        estado.aoAbrirTunel()
        assertEquals("Sessão até 14:30", estado.textoNotificacao("14:30"))
    }

    @Test fun revogacaoSemConsentimentoPreservaSessaoEAguardaConsentimento() {
        val estado = EstadoReconexaoVpn()
        estado.aoAbrirTunel()
        estado.aoRevogar()

        val semPermissao = estado.avaliar(sessaoAtiva = true, agoraMs = 1_000L, temConsentimento = false)
        assertTrue(semPermissao.fecharTunel)
        assertTrue(semPermissao.gravarSessao)
        assertFalse(semPermissao.tentarReligar)
        assertFalse(semPermissao.encerrar)
        assertEquals("Sessão até 14:30 · toque para reconectar a VPN", estado.textoNotificacao("14:30"))

        estado.aoSolicitarReconexao()
        val comPermissao = estado.avaliar(sessaoAtiva = true, agoraMs = 2_000L, temConsentimento = true)
        assertFalse(comPermissao.fecharTunel)
        assertTrue(comPermissao.tentarReligar)
        assertFalse(comPermissao.encerrar)

        estado.aoAbrirTunel()
        assertEquals("Sessão até 14:30", estado.textoNotificacao("14:30"))
    }

    @Test fun detectaEOrientaDnsParticularEstrito() {
        assertNull(DnsParticular.servidorEstrito(false, "dns.google"))
        assertNull(DnsParticular.servidorEstrito(true, null))
        assertNull(DnsParticular.servidorEstrito(true, "  "))
        assertEquals("dns.google", DnsParticular.servidorEstrito(true, " dns.google "))
        assertNull(DnsParticular.avisoEstrito(null))
        val aviso = DnsParticular.avisoEstrito("dns.google")!!
        assertTrue(aviso.contains("dns.google"))
        assertTrue(aviso.contains("PrivateDnsBroken"))
    }
}

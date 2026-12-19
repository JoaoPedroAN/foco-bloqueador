package br.foco.bloqueador

import android.accessibilityservice.AccessibilityServiceInfo
import android.view.accessibility.AccessibilityManager
import androidx.compose.ui.semantics.SemanticsProperties
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onNodeWithTag
import androidx.compose.ui.test.performTextInput
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.io.File
import androidx.compose.ui.test.junit4.createAndroidComposeRule
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performScrollTo
import androidx.test.ext.junit.runners.AndroidJUnit4
import org.junit.Assert.assertFalse
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class PainelFocoIntegradoTeste {
    @get:Rule val regra = createAndroidComposeRule<MainActivity>()

    @Test fun recusaDoDialogoOficialNaoIniciaSessao() {
        val ctx = regra.activity.applicationContext
        val pacote = ctx.packageName
        val op = Regex("ACTIVATE_VPN: (allow|ignore|deny|default)")
            .find(Shell.executar("appops get $pacote ACTIVATE_VPN"))?.groupValues?.get(1) ?: "default"
        val device = androidx.test.uiautomator.UiDevice.getInstance(
            androidx.test.platform.app.InstrumentationRegistry.getInstrumentation())
        try {
            Shell.executar("appops set $pacote ACTIVATE_VPN default")
            regra.activityRule.scenario.recreate()
            regra.onNodeWithText("VPN: verificar se necessário").performScrollTo().performClick()
            regra.onNodeWithText("Continuar para VPN").performClick()
            val cancelar = androidx.test.uiautomator.By.pkg("com.android.vpndialogs").text("Cancel")
            assertTrue(device.wait(androidx.test.uiautomator.Until.hasObject(cancelar), 10_000))
            Shell.foto("a06-recusar-vpn")
            // A janela pode ser recriada durante a captura. Obter os limites na �rvore atual.
            var tocou = false
            regra.waitUntil(10_000) {
                try {
                    val centro = device.findObject(cancelar)?.visibleCenter
                    if (centro != null) tocou = device.click(centro.x, centro.y)
                    tocou
                } catch (_: androidx.test.uiautomator.StaleObjectException) {
                    false
                }
            }
            assertTrue(device.wait(androidx.test.uiautomator.Until.gone(cancelar), 10_000))
            regra.waitUntil(10_000) {
                regra.onAllNodesWithText("VPN: pendente").fetchSemanticsNodes().isNotEmpty()
            }
            assertFalse(ControleGlobal.obter(ctx).bloqueioAtivo)
            assertTrue(android.net.VpnService.prepare(ctx) != null)
        } finally {
            Shell.executar("appops set $pacote ACTIVATE_VPN $op")
        }
    }

    @Test fun confirmacaoDevIniciaSessaoRealQueExpira() {
        val contexto = regra.activity.applicationContext
        val pacote = contexto.packageName
        val servicosChave = "secure enabled_accessibility_services"
        val ativoChave = "secure accessibility_enabled"
        val servicosOriginais = Shell.executar("settings get $servicosChave").trim()
        val ativoOriginal = Shell.executar("settings get $ativoChave").trim()
        val vpnOriginal = Regex("ACTIVATE_VPN: (allow|ignore|deny|default)")
            .find(Shell.executar("appops get $pacote ACTIVATE_VPN"))?.groupValues?.get(1) ?: "default"
        val arquivoLista = File(contexto.filesDir, "lista.json")
        val listaOriginal = arquivoLista.takeIf { it.isFile }?.readBytes()
        val controle = ControleGlobal.obter(contexto)
        assertFalse("teste precisa começar fora da sessão", controle.bloqueioAtivo)

        try {
            val servico = "$pacote/br.foco.bloqueador.FocoAcessibilidade"
            val servicos = (servicosOriginais.split(':').filter { it.isNotBlank() && it != "null" } + servico).distinct()
            Shell.executar("settings put $servicosChave ${servicos.joinToString(":")}")
            Shell.executar("settings put $ativoChave 1")
            Shell.executar("appops set $pacote ACTIVATE_VPN allow")
            val acessibilidade = contexto.getSystemService(AccessibilityManager::class.java)
            regra.waitUntil(15_000) {
                acessibilidade.getEnabledAccessibilityServiceList(AccessibilityServiceInfo.FEEDBACK_ALL_MASK)
                    .any { it.resolveInfo.serviceInfo.packageName == pacote }
            }
            regra.activityRule.scenario.recreate()
            regra.onNodeWithText("VPN: verificar se necessário").performScrollTo().performClick()
            regra.onNodeWithText("Continuar para VPN").performClick()
            regra.waitUntil(30_000) {
                regra.onAllNodesWithText("VPN: concluído").fetchSemanticsNodes().isNotEmpty()
            }
            assertFalse(controle.bloqueioAtivo)
            Shell.executar("appops set $pacote ACTIVATE_VPN ignore")
            regra.activityRule.scenario.recreate()
            regra.onNodeWithText("VPN: verificar se necessário").assertExists()
            assertTrue(Shell.executar("appops get $pacote ACTIVATE_VPN").contains("ignore"))
            assertFalse(controle.bloqueioAtivo)
            Shell.executar("appops set $pacote ACTIVATE_VPN allow")
            regra.onNodeWithText("VPN: verificar se necessário").performScrollTo().performClick()
            regra.onNodeWithText("Continuar para VPN").performClick()
            regra.waitUntil(10_000) {
                regra.onAllNodesWithText("VPN: concluído").fetchSemanticsNodes().isNotEmpty()
            }
            assertFalse(controle.bloqueioAtivo)
            regra.onNodeWithText("1 min").performScrollTo().performClick()
            regra.onNodeWithText("Revisar sessão").performScrollTo().performClick()
            assertFalse(controle.bloqueioAtivo)
            fun aviso() = regra.onNodeWithText("Não será possível parar até", substring = true)
                .fetchSemanticsNode().config[SemanticsProperties.Text].joinToString()
            var mensagemConfirmada = ""
            for (tentativa in 1..3) {
                mensagemConfirmada = aviso()
                regra.onNodeWithText("Confirmar").performClick()
                regra.waitUntil(10_000) {
                    controle.bloqueioAtivo ||
                        regra.onAllNodesWithText("Confirmar").fetchSemanticsNodes().isNotEmpty()
                }
                if (controle.bloqueioAtivo) break
            }
            assertTrue("início não aceito em três tentativas", controle.bloqueioAtivo)
            regra.waitUntil(25_000) {
                controle.bloqueioAtivo && Shell.executar("ip -4 addr show").contains("10.77.0.2/")
            }
            regra.waitUntil(5_000) {
                regra.onAllNodesWithText("Sessão em andamento").fetchSemanticsNodes().isNotEmpty()
            }
            val fim = DateTimeFormatter.ofPattern("HH:mm").withZone(ZoneId.systemDefault()).format(controle.fimUtc)
            assertTrue(mensagemConfirmada.contains("até $fim."))
            fun segundos() = regra.onNodeWithTag("contagem").fetchSemanticsNode()
                .config[SemanticsProperties.Text].single().text.split(":")
                .fold(0) { total, parte -> total * 60 + parte.toInt() }
            val primeiraContagem = segundos()
            regra.waitUntil(5_000) { segundos() < primeiraContagem }
            regra.onNodeWithTag("contagem").performScrollTo()
            Shell.foto("a06-05-sessao-real-dev")
            regra.onNodeWithTag("item").performScrollTo().performTextInput("a06-example.org")
            regra.onNodeWithText("Adicionar").performScrollTo().performClick()
            assertTrue(controle.lista().bloqueia("a06-example.org"))
            regra.waitUntil(95_000) {
                !controle.bloqueioAtivo && !Shell.executar("ip -4 addr show").contains("10.77.0.2/")
            }
            regra.waitUntil(5_000) {
                regra.onAllNodesWithText("Sessão de foco").fetchSemanticsNodes().isNotEmpty()
            }
            regra.onNodeWithText("Remover a06-example.org").performScrollTo().performClick()
            assertFalse(controle.lista().bloqueia("a06-example.org"))
        } finally {
            try {
                regra.waitUntil(95_000) { !controle.bloqueioAtivo }
            } finally {
                if (listaOriginal == null) arquivoLista.delete() else arquivoLista.writeBytes(listaOriginal)
                restaurar(servicosChave, servicosOriginais)
                restaurar(ativoChave, ativoOriginal)
                Shell.executar("appops set $pacote ACTIVATE_VPN $vpnOriginal")
            }
        }
        assertTrue("a sessão real deve ter horário de fim registrado", controle.fimUtc != null)
    }

    private fun restaurar(chave: String, valor: String) {
        if (valor == "null" || valor.isBlank()) Shell.executar("settings delete $chave")
        else Shell.executar("settings put $chave $valor")
    }
}

package br.foco.bloqueador

import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.junit4.createAndroidComposeRule
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performScrollTo
import androidx.test.ext.junit.runners.AndroidJUnit4
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class PainelFocoIntegradoTeste {
    @get:Rule val regra = createAndroidComposeRule<MainActivity>()

    @Test fun confirmacaoDevIniciaSessaoRealQueExpira() {
        val contexto = regra.activity.applicationContext
        val pacote = contexto.packageName
        val servicosChave = "secure enabled_accessibility_services"
        val ativoChave = "secure accessibility_enabled"
        val servicosOriginais = Shell.executar("settings get $servicosChave").trim()
        val ativoOriginal = Shell.executar("settings get $ativoChave").trim()
        val vpnOriginal = Regex("ACTIVATE_VPN: (allow|ignore|deny|default)")
            .find(Shell.executar("appops get $pacote ACTIVATE_VPN"))?.groupValues?.get(1) ?: "default"
        val controle = ControleGlobal.obter(contexto)
        assertFalse("teste precisa começar fora da sessão", controle.bloqueioAtivo)

        try {
            val servico = "$pacote/br.foco.bloqueador.FocoAcessibilidade"
            val servicos = (servicosOriginais.split(':').filter { it.isNotBlank() && it != "null" } + servico).distinct()
            Shell.executar("settings put $servicosChave ${servicos.joinToString(":")}")
            Shell.executar("settings put $ativoChave 1")
            Shell.executar("appops set $pacote ACTIVATE_VPN allow")
            regra.activityRule.scenario.recreate()

            regra.onNodeWithText("1 min").performClick()
            regra.onNodeWithText("Revisar sessão").performScrollTo().performClick()
            assertFalse(controle.bloqueioAtivo)
            regra.onNodeWithText("Confirmar").performClick()
            regra.waitUntil(25_000) {
                controle.bloqueioAtivo && Shell.executar("ip -4 addr show").contains("10.77.0.2/")
            }
            regra.onNodeWithText("Sessão em andamento").assertIsDisplayed()
            Shell.foto("a06-05-sessao-real-dev")
            regra.waitUntil(95_000) {
                !controle.bloqueioAtivo && !Shell.executar("ip -4 addr show").contains("10.77.0.2/")
            }
            regra.onNodeWithText("Sessão de foco").assertIsDisplayed()
        } finally {
            try {
                regra.waitUntil(95_000) { !controle.bloqueioAtivo }
            } finally {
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

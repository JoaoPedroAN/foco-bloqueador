package br.foco.bloqueador

import androidx.compose.material3.MaterialTheme
import androidx.compose.ui.test.assertCountEquals
import androidx.compose.ui.test.performTouchInput
import androidx.compose.ui.test.click
import androidx.compose.ui.test.assertIsEnabled
import androidx.compose.ui.test.assertTextContains
import androidx.compose.ui.test.performSemanticsAction
import androidx.compose.ui.semantics.SemanticsActions
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.assertIsNotEnabled
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onNodeWithTag
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performScrollTo
import androidx.compose.ui.test.performTextInput
import androidx.test.ext.junit.runners.AndroidJUnit4
import br.foco.bloqueador.nucleo.GrupoBloqueio
import br.foco.bloqueador.nucleo.ItemLista
import br.foco.bloqueador.nucleo.ListaBloqueio
import br.foco.bloqueador.nucleo.TipoItem
import java.time.Instant
import java.time.ZoneOffset
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class PainelFocoTeste {
    @get:Rule val regra = createComposeRule()

    private val estado = EstadoPainel(
        permissoes = mapOf(
            PermissaoPainel.VPN to true,
            PermissaoPainel.ACESSIBILIDADE to false,
            PermissaoPainel.ADMIN to false,
            PermissaoPainel.BATERIA to false,
            PermissaoPainel.RESTRITAS to null,
        ),
        lista = ListaBloqueio(grupos = listOf(GrupoBloqueio("teste", "Grupo de teste", dominios = listOf("example.org")))),
    )

    private fun montar(
        dados: EstadoPainel = estado,
        agora: () -> Instant = { Instant.parse("2026-12-18T17:00:00Z") },
        prever: (Instant, Int) -> Instant = { inicio, min -> inicio.plusSeconds(min * 60L) },
        aoConfirmar: (Int) -> Unit = {},
        aoAdicionar: (ItemLista) -> String? = { null },
    ) {
        regra.setContent {
            MaterialTheme {
                PainelFoco(
                    estado = dados,
                    agora = agora,
                    preverFim = prever,
                    fuso = ZoneOffset.UTC,
                    aoAbrirPermissao = {},
                    aoConfirmar = { minutos, _ -> aoConfirmar(minutos) },
                    aoAdicionar = aoAdicionar,
                    aoAlterarGrupo = { _, _ -> null },
                    aoRemover = { _, _ -> null },
                )
            }
        }
    }

    @Test fun Onboarding_MostraPendencias() {
        montar()
        regra.onNodeWithText("VPN: concluído").performScrollTo().assertIsDisplayed()
        regra.onNodeWithText("Acessibilidade: pendente").performScrollTo().assertIsDisplayed()
        regra.onNodeWithText("Administrador do dispositivo: pendente").performScrollTo().assertIsDisplayed()
        regra.onNodeWithText("Isenção de bateria: pendente").performScrollTo().assertIsDisplayed()
        regra.onNodeWithText("Configurações restritas: verificar se necessário").performScrollTo().assertIsDisplayed()
        regra.onNodeWithText("Se o Android impedir a ativação", substring = true).performScrollTo().assertIsDisplayed()
        Shell.foto("a06-01-permissoes")
    }

    @Test fun uniaoAtravessaMeiaNoiteEReconfirma() {
        var fim = Instant.parse("2026-12-19T01:15:00Z")
        var pedido: Int? = null
        montar(agora = { Instant.parse("2026-12-18T23:58:00Z") },
            prever = { _, _ -> fim }, aoConfirmar = { pedido = it })
        regra.onNodeWithTag("duracao").performScrollTo().performTextInput("5")
        regra.onNodeWithText("Revisar sessão").performScrollTo().performClick()
        regra.onNodeWithText("Não será possível parar até 01:15. Confirmar?").assertIsDisplayed()
        regra.onNodeWithText("Término em 19/12/2026").assertIsDisplayed()
        Shell.foto("a06-uniao")
        regra.runOnIdle { fim = fim.plusSeconds(900) }
        regra.onNodeWithText("Confirmar").performClick()
        regra.runOnIdle { assertNull(pedido) }
        regra.onNodeWithText("Não será possível parar até 01:30. Confirmar?").assertIsDisplayed()
        regra.onNodeWithText("Confirmar").performClick()
        regra.runOnIdle { assertEquals(5, pedido) }
    }

    @Test fun Inicio_ExigeConfirmacao() {
        var pedido: Int? = null
        montar(aoConfirmar = { pedido = it })
        regra.onNodeWithTag("duracao").performScrollTo().performTextInput("5")
        regra.onNodeWithText("Revisar sessão").performScrollTo().performClick()
        regra.onNodeWithText("Não será possível parar até 17:05. Confirmar?").assertIsDisplayed()
        regra.onNodeWithText("Sem proteção adicional contra desinstalação.").assertIsDisplayed()
        regra.onNodeWithText("O Android pode limitar o serviço em segundo plano.").assertIsDisplayed()
        regra.runOnIdle { assertNull(pedido) }
        Shell.foto("a06-02-confirmacao")
        regra.onNodeWithText("Cancelar").performClick()
        regra.runOnIdle { assertNull(pedido) }
        regra.onNodeWithText("Revisar sessão").performScrollTo().performClick()
        regra.onNodeWithText("Confirmar").performClick()
        regra.runOnIdle { assertEquals(5, pedido) }
    }

    @Test fun Inicio_ExigeReconfirmacaoQuandoHorarioMuda() {
        var agora = Instant.parse("2026-12-18T17:00:00Z")
        var pedido: Int? = null
        montar(agora = { agora }, aoConfirmar = { pedido = it })
        regra.onNodeWithTag("duracao").performScrollTo().performTextInput("5")
        regra.onNodeWithText("Revisar sessão").performScrollTo().performClick()
        regra.onNodeWithText("Não será possível parar até 17:05. Confirmar?").assertIsDisplayed()
        regra.runOnIdle { agora = agora.plusSeconds(180) }
        regra.onNodeWithText("Confirmar").performClick()
        regra.onNodeWithText("Não será possível parar até 17:08. Confirmar?").assertIsDisplayed()
        regra.runOnIdle { assertNull(pedido) }
        regra.onNodeWithText("Confirmar").performClick()
        regra.runOnIdle { assertEquals(5, pedido) }
    }

    @Test fun Onboarding_PermiteReconferirVpnAposVerificacao() {
        montar()
        regra.onNodeWithText("VPN: concluído").performScrollTo().performClick()
        regra.onNodeWithText("Continuar para VPN").assertIsDisplayed()
    }

    @Test fun horarioLocalERevisaoAposRecusaDoServico() {
        montar(estado.copy(horaLocal = true, minutosParaRevisar = 3))
        regra.onNodeWithText("Não será possível parar até 17:03. Confirmar?").assertIsDisplayed()
        regra.onNodeWithText("Horário estimado", substring = true).assertIsDisplayed()
        regra.onNodeWithText("Cancelar").performClick()
        regra.onAllNodesWithText("Confirmar").assertCountEquals(0)
    }

    @Test fun Tela_SemBotaoParar() {
        montar(estado.copy(segundosRestantes = 42))
        regra.onNodeWithText("00:00:42").assertIsDisplayed()
        regra.onAllNodesWithText("Parar").assertCountEquals(0)
        Shell.foto("a06-03-sessao")
    }

    @Test fun adicionarPorToqueComTecladoAberto() {
        var adicionado: ItemLista? = null
        montar(estado.copy(segundosRestantes = 42), aoAdicionar = { adicionado = it; null })
        val campo = regra.onNodeWithTag("item").performScrollTo()
        campo.performTouchInput { click() }
        campo.performTextInput("Example.com")
        fun teclado() = Shell.executar("dumpsys input_method").contains("mInputShown=true") ||
            Shell.executar("dumpsys window").lineSequence().any {
                it.contains("type=ime ") && it.contains("visible=true")
            }
        regra.waitUntil(8_000) { teclado() }
        val botao = regra.onNodeWithText("Adicionar").performScrollTo().assertIsDisplayed()
        Shell.foto("a06-toque-teclado")
        org.junit.Assert.assertTrue(teclado())
        botao.performTouchInput { click() }
        regra.runOnIdle { assertEquals(ItemLista(TipoItem.DOMINIO, "example.com"), adicionado) }
    }

    @Test fun Lista_SoAdicionarDuranteSessao() {
        var adicionado: ItemLista? = null
        montar(estado.copy(segundosRestantes = 42), aoAdicionar = { adicionado = it; null })
        regra.onNodeWithText("Remover example.org").performScrollTo().assertIsNotEnabled()
        regra.onNodeWithTag("item").performScrollTo().performTextInput("Example.com")
        regra.onNodeWithTag("item").assertTextContains("Example.com")
        regra.onNodeWithText("Adicionar").performScrollTo().assertIsEnabled()
            .performSemanticsAction(SemanticsActions.OnClick)
        regra.waitForIdle()
        regra.runOnIdle { assertEquals(ItemLista(TipoItem.DOMINIO, "example.com"), adicionado) }
        Shell.foto("a06-04-lista")
    }
}

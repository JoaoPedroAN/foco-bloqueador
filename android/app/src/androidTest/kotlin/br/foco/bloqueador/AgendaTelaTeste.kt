package br.foco.bloqueador

import androidx.compose.ui.test.*
import androidx.compose.ui.test.junit4.createAndroidComposeRule
import android.app.UiAutomation
import androidx.test.uiautomator.*
import androidx.test.platform.app.InstrumentationRegistry
import br.foco.bloqueador.nucleo.*
import java.time.*
import org.junit.Assert.*
import org.junit.Rule
import org.junit.Test

class AgendaTelaTeste {
    @get:Rule val regra = createAndroidComposeRule<MainActivity>()

    @Test fun Agenda_ApagarDuranteJanela_Recusado() {
        val c = ControleGlobal.obter(regra.activity)
        try {
            c.instanteSimulado = inicio
            assertTrue(c.salvarAgenda(listOf(horario)))
            assertFalse(c.salvarAgenda(emptyList()))
            assertTrue(c.janelaAtiva)
        } finally {
            limpar(c)
        }
    }

    private val inicio = LocalDate.of(2026, 12, 21).atTime(13, 0).atZone(ZoneId.systemDefault()).toInstant()
    private val horario = Horario(setOf(1), 780, 785, true)

    private fun limpar(c: ControleSessao) {
        c.instanteSimulado = inicio.plusSeconds(360)
        c.salvarAgenda(emptyList())
        c.instanteSimulado = inicio.plusSeconds(90_000)
        c.agenda()
        c.instanteSimulado = null
    }

    @Test fun Agenda_JanelaComeca_VpnLiga() {
        val ctx = regra.activity.applicationContext
        val c = ControleGlobal.obter(ctx)
        val config = Configurator.getInstance()
        val flags = config.uiAutomationFlags
        config.setUiAutomationFlags(UiAutomation.FLAG_DONT_SUPPRESS_ACCESSIBILITY_SERVICES)
        val chave = "secure enabled_accessibility_services"
        val original = Shell.executar("settings get $chave").trim()
        val ativo = Shell.executar("settings get secure accessibility_enabled").trim()
        val pacote = ctx.packageName
        val vpn = Regex("ACTIVATE_VPN: (allow|ignore|deny|default)")
            .find(Shell.executar("appops get $pacote ACTIVATE_VPN"))?.groupValues?.get(1) ?: "default"
        val arquivo = java.io.File(ctx.filesDir, "lista.json")
        val anterior = arquivo.takeIf { it.isFile }?.readBytes()
        try {
            val servicos = listOf(original, "$pacote/br.foco.bloqueador.FocoAcessibilidade")
                .filter { it != "null" && it.isNotEmpty() }.joinToString(":")
            Shell.executar("settings put $chave $servicos")
            Shell.executar("settings put secure accessibility_enabled 1")
            Shell.executar("appops set $pacote ACTIVATE_VPN allow")
            assertNull(android.net.VpnService.prepare(ctx))
            assertNull(c.adicionarItem(ItemLista.criar(TipoItem.PACOTE_ANDROID, "br.foco.alvo")!!))
            c.instanteSimulado = inicio.minusSeconds(30)
            assertTrue(c.salvarAgenda(listOf(horario)))
            assertFalse(c.bloqueioAtivo)
            c.instanteSimulado = inicio
            AgendaAndroid.verificar(ctx)
            regra.waitUntil(20_000) { Shell.executar("ip -4 addr show").contains("10.77.0.2/") }
            Shell.executar("am start -n br.foco.alvo/.AlvoActivity")
            val device = UiDevice.getInstance(InstrumentationRegistry.getInstrumentation())
            assertTrue(device.wait(Until.hasObject(By.pkg(pacote).text("Bloqueado até 13:05")), 10_000))
            Shell.foto("a08-02-bloqueio")
            c.instanteSimulado = inicio.plusSeconds(300)
            AgendaAndroid.verificar(ctx)
            regra.waitUntil(15_000) { !c.bloqueioAtivo && !Shell.executar("ip -4 addr show").contains("10.77.0.2/") }
            device.pressBack()
        } finally {
            limpar(c)
            AgendaAndroid.verificar(ctx)
            if (anterior == null) arquivo.delete() else arquivo.writeBytes(anterior)
            for ((k, v) in listOf(chave to original, "secure accessibility_enabled" to ativo)) {
                Shell.executar(if (v == "null" || v.isEmpty()) "settings delete $k" else "settings put $k $v")
            }
            Shell.executar("appops set $pacote ACTIVATE_VPN $vpn")
            config.setUiAutomationFlags(flags)
        }
    }

    @Test fun checklistEHorarios() {
        regra.onNodeWithText("Alarmes exatos:", substring = true).performScrollTo().assertIsDisplayed()
        regra.onNodeWithText("Horários").performScrollTo().performClick()
        regra.onNodeWithText("Salvar horário").performScrollTo().assertIsDisplayed()
        Shell.foto("a08-01-horarios")
    }
}

package br.foco.bloqueador

import android.app.UiAutomation
import android.os.SystemClock
import android.util.Log
import androidx.test.uiautomator.By
import androidx.test.uiautomator.Configurator
import androidx.test.uiautomator.UiDevice
import androidx.test.uiautomator.Until
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import org.junit.Assert.assertFalse
import androidx.test.core.app.ActivityScenario
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import br.foco.bloqueador.nucleo.ItemLista
import br.foco.bloqueador.nucleo.ListaPadrao
import br.foco.bloqueador.nucleo.RepositorioLista
import br.foco.bloqueador.nucleo.TipoItem
import java.io.File
import java.time.Duration
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith

/** Prova do A03 no emulador: app da lista leva à tela de bloqueio em até 1 s; app fora da lista abre; depois do fim abre. */
@RunWith(AndroidJUnit4::class)
class AcessibilidadeBloqueiaAppTeste {
    private val alvo = "br.foco.alvo"
    private val inst = InstrumentationRegistry.getInstrumentation()
    private val ctx = inst.targetContext
    private val telaAlvo = By.pkg(alvo).text("APP ALVO DE TESTE (aberto)")

    private fun abrir() {
        Shell.executar("am start -n $alvo/.AlvoActivity")
    }

    @Test
    fun acessibilidade_AbrirAppAlvo_MostraTelaDeBloqueio() {
        val config = Configurator.getInstance()
        val flags = config.uiAutomationFlags
        val espera = config.waitForIdleTimeout
        config.setUiAutomationFlags(UiAutomation.FLAG_DONT_SUPPRESS_ACCESSIBILITY_SERVICES)
            .setWaitForIdleTimeout(0)
        val servicos = Shell.executar("settings get secure enabled_accessibility_services").trim()
        val servico = "${ctx.packageName}/br.foco.bloqueador.FocoAcessibilidade"
        val lista = listOf(servicos, servico).filter { it != "null" && it.isNotBlank() }.joinToString(":")
        try {
            Shell.executar("settings put secure enabled_accessibility_services $lista")
            Shell.executar("settings put secure accessibility_enabled 1")
            assertEquals("serviço habilitado", lista, Shell.executar("settings get secure enabled_accessibility_services").trim())
            provar(UiDevice.getInstance(inst))
        } finally {
            Shell.executar("am force-stop $alvo")
            if (servicos.isBlank() || servicos == "null") Shell.executar("settings delete secure enabled_accessibility_services")
            else Shell.executar("settings put secure enabled_accessibility_services $servicos")
            config.setWaitForIdleTimeout(espera).setUiAutomationFlags(flags)
        }
    }

    private fun provar(device: UiDevice) {
        File(ctx.filesDir, "sessao.json").delete()
        RepositorioLista(File(ctx.filesDir, "lista.json"))
            .salvar(ListaPadrao.atual.comItem(ItemLista.criar(TipoItem.PACOTE_ANDROID, alvo)!!))

        dispensarAnr(device)
        abrir()
        val limiteAntes = SystemClock.elapsedRealtime() + 15000
        while (!device.hasObject(telaAlvo) && SystemClock.elapsedRealtime() < limiteAntes) {
            dispensarAnr(device)
            SystemClock.sleep(300)
        }
        if (!device.hasObject(telaAlvo)) {
            Log.e("A03Prova", "alvo antes da sessão ausente: pkg=${device.currentPackageName}")
            Shell.foto("erro-antes-da-sessao")
            org.junit.Assert.fail("alvo antes da sessão (pkg=${device.currentPackageName})")
        }
        Shell.foto("03a-app-antes-da-sessao")
        device.pressHome()
        assertTrue(device.wait(Until.gone(telaAlvo), 8000))
        val controle = ControleGlobal.obter(ctx)
        assertTrue(controle.iniciar(Duration.ofMinutes(1)).aceita)
        dispensarAnr(device)
        val fim = DateTimeFormatter.ofPattern("HH:mm").format(controle.fimUtc!!.atZone(ZoneId.systemDefault()))
        val frio = medir(device, "frio", fim)
        val voltar = device.findObject(By.pkg(ctx.packageName).text("Voltar ao início"))
        assertTrue("botão de retorno ausente", voltar != null)
        voltar!!.click()
        assertTrue(device.wait(Until.gone(By.pkg(ctx.packageName)), 8000))

        ActivityScenario.launch(MainActivity::class.java).use {
            assertTrue("tela inicial do Foco", device.wait(Until.hasObject(By.pkg(ctx.packageName).text("Foco")), 10000))
        }
        device.pressHome()
        assertTrue(device.wait(Until.gone(By.pkg(ctx.packageName)), 8000))
        dispensarAnr(device)
        val aquecido = medir(device, "aquecido", fim)

        device.pressHome()
        Shell.executar("am start -a android.intent.action.VIEW -d https://example.com -p com.android.chrome")
        assertTrue(device.wait(Until.hasObject(By.pkg("com.android.chrome")), 15000))
        Shell.foto("03c-app-fora-da-lista-abre")
        assertEquals("com.android.chrome", device.currentPackageName)
        assertTrue(controle.bloqueioAtivo)
        device.pressHome()

        val limite = SystemClock.elapsedRealtime() + 75000
        while (controle.bloqueioAtivo && SystemClock.elapsedRealtime() < limite) SystemClock.sleep(500)
        assertFalse(controle.bloqueioAtivo)
        abrir()
        assertTrue("alvo após expirar", device.wait(Until.hasObject(telaAlvo), 10000))
        Shell.foto("03d-app-depois-do-fim")
        assertTrue(device.hasObject(telaAlvo))
        assertEquals(alvo, device.currentPackageName)
        assertTrue("frio: atraso ${frio / 1e6} ms (limite 1000 ms)", frio in 0L..1_000_000_000L)
        assertTrue("aquecido: atraso ${aquecido / 1e6} ms (limite 1000 ms)", aquecido in 0L..1_000_000_000L)
    }

    private fun medir(device: UiDevice, caso: String, fim: String): Long {
        val textoEsperado = "Bloqueado até $fim"
        val titulo = By.pkg(ctx.packageName).text(textoEsperado)
        assertFalse(device.hasObject(titulo))

        // Mesmo relógio nos dois processos. O primeiro onResume do alvo inclui a entrega do
        // evento, a decisão e a abertura da tela. O fim é o primeiro quadro submetido com o texto correto.
        // O UI Automator confirma a mensagem separadamente.
        val quadro = java.util.concurrent.atomic.AtomicLong()
        val quadrosDescartados = java.util.concurrent.atomic.AtomicInteger()
        val pedidoRef = java.util.concurrent.atomic.AtomicLong()
        fun registrarQuandoPronto(decor: android.view.View) {
            decor.viewTreeObserver.registerFrameCommitCallback {
                if (decor.isShown && decor.windowVisibility == android.view.View.VISIBLE && temTextoVisivel(decor, textoEsperado)) {
                    quadro.compareAndSet(0L, SystemClock.elapsedRealtimeNanos())
                } else if (quadro.get() == 0L && SystemClock.elapsedRealtimeNanos() < pedidoRef.get() + 10_000_000_000L) {
                    quadrosDescartados.incrementAndGet()
                    decor.post { registrarQuandoPronto(decor) }
                }
            }
        }
        val callback = androidx.test.runner.lifecycle.ActivityLifecycleCallback { activity, stage ->
            if (activity is BloqueioActivity && stage == androidx.test.runner.lifecycle.Stage.RESUMED) {
                registrarQuandoPronto(activity.window.decorView)
            }
        }
        val monitor = androidx.test.runner.lifecycle.ActivityLifecycleMonitorRegistry.getInstance()
        monitor.addLifecycleCallback(callback)
        val pedido = SystemClock.elapsedRealtimeNanos()
        pedidoRef.set(pedido)
        try {
            abrir()
            val prazo = pedido + 10_000_000_000L
            while (quadro.get() == 0L && SystemClock.elapsedRealtimeNanos() < prazo) SystemClock.sleep(10)
        } finally {
            monitor.removeLifecycleCallback(callback)
        }
        val exibicao = quadro.get()
        assertTrue("título de bloqueio ausente", device.wait(Until.hasObject(titulo), 8000))
        val confirmado = SystemClock.elapsedRealtimeNanos()
        Shell.foto("03-recurso-funcionando-$caso")
        assertEquals(ctx.packageName, device.currentPackageName)
        assertTrue(device.hasObject(titulo))
        val abertura = Regex("""aberturaNs=(\d+)""").findAll(Shell.executar("logcat -d -s A03Alvo:I"))
            .map { it.groupValues[1].toLong() }.firstOrNull { it >= pedido }
            ?: error("aberturaNs do alvo não encontrada após pedidoNs=$pedido")
        assertTrue("$caso: nenhum quadro confirmado", exibicao > 0L)
        val atraso = exibicao - abertura
        val atrasoUi = confirmado - abertura
        Log.i("A03Prova", "caso=$caso pedidoNs=$pedido aberturaNs=$abertura quadroNs=$exibicao uiNs=$confirmado quadrosDescartados=${quadrosDescartados.get()} atrasoMs=${atraso / 1e6} atrasoUiMs=${atrasoUi / 1e6} limiteMs=1000 fim=$fim")

        return atraso
    }

    private fun dispensarAnr(device: UiDevice) {
        device.findObject(By.pkg("android").text("Wait"))?.click()
    }

    private fun temTextoVisivel(view: android.view.View, texto: String): Boolean {
        if (view is android.widget.TextView && view.isShown && view.text?.toString() == texto) return true
        if (view is android.view.ViewGroup) {
            for (i in 0 until view.childCount) {
                if (temTextoVisivel(view.getChildAt(i), texto)) return true
            }
        }
        return false
    }
}

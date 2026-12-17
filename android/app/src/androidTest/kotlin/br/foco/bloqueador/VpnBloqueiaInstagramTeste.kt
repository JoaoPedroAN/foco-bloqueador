package br.foco.bloqueador

import android.net.VpnService
import androidx.test.uiautomator.By
import androidx.test.uiautomator.UiDevice
import androidx.test.uiautomator.Until
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import androidx.test.core.app.ActivityScenario
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import br.foco.bloqueador.nucleo.ItemLista
import br.foco.bloqueador.nucleo.ListaPadrao
import br.foco.bloqueador.nucleo.RepositorioLista
import br.foco.bloqueador.nucleo.TipoItem
import java.io.File
import java.net.InetAddress
import java.net.UnknownHostException
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Test
import org.junit.runner.RunWith

/** Prova do A02 no emulador: com sessão ativa instagram.com não resolve e o resto sim; depois do fim volta. */
@RunWith(AndroidJUnit4::class)
class VpnBloqueiaInstagramTeste {

    private fun resolve(nome: String): InetAddress? = try { InetAddress.getByName(nome) } catch (_: UnknownHostException) { null }

    private fun esperar(segundos: Int, condicao: () -> Boolean): Boolean {
        val limite = System.currentTimeMillis() + segundos * 1000L
        while (System.currentTimeMillis() < limite) { if (condicao()) return true; Thread.sleep(1000) }
        return condicao()
    }

    @Test
    fun vpn_InstagramNaoResolve_GoogleResolve() {
        val inst = InstrumentationRegistry.getInstrumentation()
        val ctx = inst.targetContext
        // P1 (revisor A02): esperar cada comando terminar antes de conferir o resultado.
        Shell.executar("appops set ${ctx.packageName} ACTIVATE_VPN allow")
        Shell.executar("pm grant ${ctx.packageName} android.permission.POST_NOTIFICATIONS")
        assertNull("o consentimento de VPN deveria estar liberado pelo appops", VpnService.prepare(ctx))

        File(ctx.filesDir, "sessao.json").delete()
        RepositorioLista(File(ctx.filesDir, "lista.json"))
            .salvar(ListaPadrao.atual.comItem(ItemLista.criar(TipoItem.DOMINIO, "instagram.com")!!))

        // Antes da sessão: nada bloqueado.
        assertNotNull("sem sessão, instagram.com resolve", resolve("instagram.com"))

        ActivityScenario.launch(MainActivity::class.java).use {
            FocoVpnService.iniciar(ctx, minutos = 1)
            assertTrue("com a sessão ativa, instagram.com deixa de resolver", esperar(40) { resolve("instagram.com") == null })
            assertNull(resolve("www.instagram.com"))
            assertNotNull("google.com continua resolvendo", resolve("google.com"))
            assertNotNull("example.com continua resolvendo", resolve("example.com"))
            // P4: esperar passar a retenção inicial da notificação de serviço em primeiro plano.
            Thread.sleep(11000)
            Shell.executar("cmd statusbar expand-notifications")
            try {
                val fim = ControleGlobal.obter(ctx).fimUtc!!.atZone(ZoneId.systemDefault())
                val texto = "Sessão até " + DateTimeFormatter.ofPattern("HH:mm").format(fim)
                val visivel = UiDevice.getInstance(inst).wait(Until.hasObject(By.text(texto)), 12000)
                Shell.foto("03b-notificacao-sessao")
                assertTrue("notificação deveria mostrar $texto", visivel)
            } finally {
                Shell.executar("cmd statusbar collapse")
            }
            assertTrue("depois do fim (1 min), instagram.com volta a resolver", esperar(110) { resolve("instagram.com") != null })
            assertNotNull(resolve("google.com"))
        }
    }
}

package br.foco.bloqueador

import android.app.UiAutomation
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import android.os.SystemClock
import android.util.Log
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import androidx.test.uiautomator.By
import androidx.test.uiautomator.Configurator
import androidx.test.uiautomator.UiDevice
import androidx.test.uiautomator.Until
import br.foco.bloqueador.nucleo.ItemLista
import br.foco.bloqueador.nucleo.ListaPadrao
import br.foco.bloqueador.nucleo.RepositorioLista
import br.foco.bloqueador.nucleo.TipoItem
import java.io.File
import java.time.Duration
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class AcessibilidadeBloqueiaUrlTeste {
    private val chrome = "com.android.chrome"
    private val inst = InstrumentationRegistry.getInstrumentation()
    private val ctx = inst.targetContext
    private val barra = By.res(chrome, "url_bar")
    private val barraEmEdicao = By.res(chrome, "url_bar").focused(true)
    private val siteLivre = By.pkg(chrome).text("Example Domain")
    private val tituloBloqueio = By.pkg(ctx.packageName).textStartsWith("Bloqueado até ")
    private val instagram = "https://instagram.com/"

    @Test
    fun Acessibilidade_ChromeInstagram_MostraTelaDeBloqueio() {
        val config = Configurator.getInstance()
        val flags = config.uiAutomationFlags
        val espera = config.waitForIdleTimeout
        config.setUiAutomationFlags(UiAutomation.FLAG_DONT_SUPPRESS_ACCESSIBILITY_SERVICES)
            .setWaitForIdleTimeout(0)
        val servicosChave = "secure enabled_accessibility_services"
        val acessibilidadeChave = "secure accessibility_enabled"
        val servicosAnteriores = Shell.executar("settings get $servicosChave").trim()
        val acessibilidadeAnterior = Shell.executar("settings get $acessibilidadeChave").trim()
        val servico = "${ctx.packageName}/br.foco.bloqueador.FocoAcessibilidade"
        val servicos = listOf(servicosAnteriores, servico)
            .filter { it != "null" && it.isNotBlank() }.joinToString(":")
        val device = UiDevice.getInstance(inst)
        try {
            Shell.executar("settings put $servicosChave $servicos")
            Shell.executar("settings put $acessibilidadeChave 1")
            assertEquals(servicos, Shell.executar("settings get $servicosChave").trim())

            val controle = ControleGlobal.obter(ctx)
            assertFalse("começar sem outra sessão", controle.bloqueioAtivo)
            RepositorioLista(File(ctx.filesDir, "lista.json"))
                .salvar(ListaPadrao.atual.comItem(ItemLista.criar(TipoItem.DOMINIO, "instagram.com")!!))

            abrirSiteLivre(device)
            assertTrue(controle.iniciar(Duration.ofMinutes(1)).aceita)
            try {
                verificarSemVpn()
                abrirSiteLivre(device)
                assertTrue(controle.bloqueioAtivo)
                assertFalse(device.hasObject(tituloBloqueio))
                Shell.foto("a04-03a-chrome-site-livre")
                Log.i("A04Prova", "sessão ativa sem VPN; site livre renderizado no Chrome")

                val hora = DateTimeFormatter.ofPattern("HH:mm")
                    .format(controle.fimUtc!!.atZone(ZoneId.systemDefault()))
                digitarNaBarra(device, instagram)
                val bloqueado = device.wait(Until.hasObject(By.pkg(ctx.packageName).text("Bloqueado até $hora")), 8_000)
                Shell.foto(if (bloqueado) "a04-03-recurso-funcionando" else "a04-01-chrome-sem-bloqueio")
                verificarSemVpn()
                assertTrue("a sessão ainda está ativa", controle.bloqueioAtivo)
                assertTrue("Instagram digitado na barra com sessão ativa deve mostrar Bloqueado até $hora", bloqueado)
                assertEquals(ctx.packageName, device.currentPackageName)
                Log.i("A04Prova", "sessão ativa sem VPN; tela de bloqueio confirmada")
            } finally {
                val prazo = SystemClock.elapsedRealtime() + 75_000
                while (controle.bloqueioAtivo && SystemClock.elapsedRealtime() < prazo) SystemClock.sleep(250)
            }
            assertFalse("a sessão expirou pelo relógio", controle.bloqueioAtivo)

            abrirSiteLivre(device)
            digitarNaBarra(device, instagram)
            assertTrue("Instagram aparece na barra após a sessão",
                device.wait(Until.hasObject(By.res(chrome, "url_bar").focused(false).textContains("instagram.com")), 10_000))
            assertFalse("Instagram não deve disparar bloqueio após expirar",
                device.wait(Until.hasObject(tituloBloqueio), 4_000))
            assertEquals(chrome, device.currentPackageName)
            Shell.foto("a04-03b-chrome-depois-do-fim")
            Log.i("A04Prova", "sessão expirada; Chrome segue em primeiro plano no Instagram")
        } finally {
            Shell.executar("am force-stop $chrome")
            restaurar(servicosChave, servicosAnteriores)
            restaurar(acessibilidadeChave, acessibilidadeAnterior)
            config.setWaitForIdleTimeout(espera).setUiAutomationFlags(flags)
        }
    }

    private fun abrirSiteLivre(device: UiDevice) {
        Shell.executar("am start -a android.intent.action.VIEW -d https://example.com/ -p $chrome")
        assertTrue("example.com renderiza o título no Chrome", device.wait(Until.hasObject(siteLivre), 18_000))
        assertEquals(chrome, device.currentPackageName)
    }

    private fun digitarNaBarra(device: UiDevice, url: String) {
        val campo = device.wait(Until.findObject(barra), 8_000) ?: error("barra de endereço do Chrome ausente")
        campo.click()
        val edicao = device.wait(Until.findObject(barraEmEdicao), 8_000)
            ?: error("barra de endereço do Chrome não recebeu foco")
        edicao.setText(url)
        assertEquals(url, edicao.text)
        val sugestao = device.wait(Until.findObject(By.pkg(chrome).text(url.trimEnd('/'))), 8_000)
            ?: error("Chrome não sugeriu navegar para o endereço digitado")
        sugestao.click()
        assertTrue("Chrome saiu da edição da barra", device.wait(Until.gone(barraEmEdicao), 8_000))
    }

    private fun verificarSemVpn() {
        val automacao = inst.getUiAutomation(UiAutomation.FLAG_DONT_SUPPRESS_ACCESSIBILITY_SERVICES)
        automacao.adoptShellPermissionIdentity(android.Manifest.permission.ACCESS_NETWORK_STATE)
        try {
            val rede = ctx.getSystemService(ConnectivityManager::class.java)
            assertTrue("há uma rede ativa", rede.activeNetwork != null)
            assertFalse("nenhuma rede pode ser VPN", rede.allNetworks.any {
                rede.getNetworkCapabilities(it)?.hasTransport(NetworkCapabilities.TRANSPORT_VPN) == true
            })
        } finally {
            automacao.dropShellPermissionIdentity()
        }
    }

    private fun restaurar(chave: String, valor: String) {
        if (valor.isBlank() || valor == "null") Shell.executar("settings delete $chave")
        else Shell.executar("settings put $chave $valor")
    }
}

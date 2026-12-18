package br.foco.bloqueador

import android.content.Intent
import android.net.VpnService
import android.provider.Settings
import androidx.test.core.app.ActivityScenario
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import androidx.test.uiautomator.By
import androidx.test.uiautomator.BySelector
import androidx.test.uiautomator.StaleObjectException
import androidx.test.uiautomator.UiDevice
import androidx.test.uiautomator.Until
import br.foco.bloqueador.nucleo.ItemLista
import br.foco.bloqueador.nucleo.ListaPadrao
import br.foco.bloqueador.nucleo.RepositorioLista
import br.foco.bloqueador.nucleo.TipoItem
import java.io.File
import java.net.InetAddress
import java.net.UnknownHostException
import java.util.regex.Pattern
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Test
import org.junit.runner.RunWith

/** Prova oficial no emulador do fluxo de isenção de bateria e de revogação/reconexão da VPN. */
@RunWith(AndroidJUnit4::class)
class VpnReconexaoEBateriaTeste {
    private val inst = InstrumentationRegistry.getInstrumentation()
    private val ctx = inst.targetContext

    private fun resolve(nome: String): InetAddress? =
        try { InetAddress.getByName(nome) } catch (_: UnknownHostException) { null }

    private fun esperar(segundos: Int, condicao: () -> Boolean): Boolean {
        val limite = System.currentTimeMillis() + segundos * 1000L
        while (System.currentTimeMillis() < limite) {
            if (condicao()) return true
            Thread.sleep(500)
        }
        return condicao()
    }

    private fun contarLog(trecho: String): Int =
        Shell.executar("logcat -d -s FocoVpn:I").lines().count { it.contains(trecho) }

    private fun clicar(device: UiDevice, seletor: BySelector, esperaMs: Long = 10_000, mensagem: String) {
        val prazo = System.currentTimeMillis() + esperaMs
        var ultimoErro: Throwable? = null
        while (System.currentTimeMillis() < prazo) {
            val obj = device.wait(Until.findObject(seletor), 2_000)
            if (obj != null) {
                try {
                    obj.click()
                    return
                } catch (e: StaleObjectException) {
                    ultimoErro = e
                }
            }
            Thread.sleep(200)
        }
        fail("$mensagem${ultimoErro?.let { " ($it)" } ?: ""}")
    }

    @Test
    fun bateria_PedidoOficialConcedeIsencao() {
        val device = UiDevice.getInstance(inst)
        val isencaoOriginal = IsencaoDeBateria.concedida(ctx)
        try {
            Shell.executar("dumpsys deviceidle whitelist -${ctx.packageName}")
            assertTrue("isenção deve começar desativada", esperar(10) { !IsencaoDeBateria.concedida(ctx) })

            ActivityScenario.launch(OrientacaoVpnActivity::class.java).use {
                val seletorBotao = By.text("Ignorar otimização da bateria")
                if (!device.wait(Until.hasObject(seletorBotao), 8_000)) {
                    device.swipe(360, 950, 360, 350, 10)
                }
                clicar(device, seletorBotao, 8_000, "botão de isenção de bateria deve estar visível")

                val seletorPermitir = By.pkg("com.android.settings").text(Pattern.compile("Allow|Permitir", Pattern.CASE_INSENSITIVE))
                val abriu = device.wait(Until.hasObject(seletorPermitir), 10_000)
                Shell.foto("a05-bateria-dialogo")
                assertTrue("diálogo oficial ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS deve abrir", abriu)
                clicar(device, seletorPermitir, 8_000, "botão Allow do diálogo de bateria deve responder")

                val concedidaNaTela = device.wait(
                    Until.hasObject(By.pkg(ctx.packageName).text("Isenção de otimização da bateria: ativa")),
                    10_000,
                )
                Shell.foto("a05-bateria-concedida")
                assertTrue("tela de orientação deve refletir isenção concedida", concedidaNaTela)
                assertTrue("PowerManager deve confirmar isenção", IsencaoDeBateria.concedida(ctx))
            }
        } finally {
            val operador = if (isencaoOriginal) "+" else "-"
            Shell.executar("dumpsys deviceidle whitelist $operador${ctx.packageName}")
            device.pressHome()
        }
    }

    @Test
    fun vpn_RevogacaoEReconexaoPreservamSessao() {
        val device = UiDevice.getInstance(inst)
        val pacote = ctx.packageName
        val lista = File(ctx.filesDir, "lista.json")
        val listaOriginal = lista.takeIf { it.isFile }?.readBytes()
        val controle = ControleGlobal.obter(ctx)
        assertFalse("teste exige que a sessão anterior esteja encerrada", controle.bloqueioAtivo)
        val chave = "secure enabled_accessibility_services"
        val servicosOriginais = Shell.executar("settings get $chave").trim()
        val semFoco = servicosOriginais.split(':')
            .filter { it.isNotBlank() && it != "null" && !it.startsWith("$pacote/") }
            .joinToString(":")
        val appOpOriginal = Regex("ACTIVATE_VPN: (allow|ignore|deny|default)")
            .find(Shell.executar("appops get $pacote ACTIVATE_VPN"))?.groupValues?.get(1) ?: "default"

        try {
            if (semFoco.isEmpty()) Shell.executar("settings delete $chave")
            else Shell.executar("settings put $chave $semFoco")
            assertTrue("o teste de revogação precisa abrir a tela do sistema sem a trava de Configurações", run {
                esperar(15) {
                    val acessibilidade = ctx.getSystemService(android.view.accessibility.AccessibilityManager::class.java)
                    acessibilidade.getEnabledAccessibilityServiceList(android.accessibilityservice.AccessibilityServiceInfo.FEEDBACK_ALL_MASK)
                        .none { it.resolveInfo.serviceInfo.packageName == pacote }
                }
            })
            Shell.executar("appops set $pacote ACTIVATE_VPN allow")
            Shell.executar("pm grant $pacote android.permission.POST_NOTIFICATIONS")
            assertNull(VpnService.prepare(ctx))
            RepositorioLista(lista).salvar(ListaPadrao.atual.comItem(ItemLista.criar(TipoItem.DOMINIO, "instagram.com")!!))
            FocoVpnService.iniciar(ctx, minutos = 2)
            assertTrue("túnel deve subir inicialmente", esperar(40) {
                Shell.executar("ip -4 addr show").contains("10.77.0.2/") && resolve("instagram.com") == null
            })
            assertNotNull("example.com deve resolver", resolve("example.com"))

            val fimOriginal = controle.fimUtc
            assertNotNull(fimOriginal)

            for (falha in listOf("EOF", "IOException")) {
                val antes = contarLog("túnel DNS ativo")
                val interrupcoes = contarLog("leitor DNS interrompido")
                try {
                    LeituraTunel.proxima.set {
                        if (falha == "EOF") -1 else throw java.io.IOException("falha de teste")
                    }
                    assertTrue("recuperar $falha", esperar(25) {
                        if (LeituraTunel.proxima.get() != null) {
                            Shell.executar("ping -c 1 -W 1 prova-${System.nanoTime()}.invalid")
                        }
                        contarLog("leitor DNS interrompido") > interrupcoes &&
                            contarLog("túnel DNS ativo") > antes
                    })
                    assertEquals(fimOriginal, controle.fimUtc)
                    assertNotNull(resolve("example.com"))
                    assertNull(resolve("instagram.com"))
                    android.util.Log.i("A05Prova", "$falha recuperado com DNS seletivo e fim preservado")
                } finally {
                    LeituraTunel.proxima.set(null)
                }
            }

            // 1) Revogação com consentimento concedido: preserva sessão e reconecta sozinha.
            val revogacoesAntes1 = contarLog("VPN revogada")
            val tuneisAntes1 = contarLog("túnel DNS ativo")
            desconectarPeloSistema(device)
            assertTrue("onRevoke deve disparar e religar o túnel com consentimento", esperar(25) {
                contarLog("VPN revogada") > revogacoesAntes1 &&
                    contarLog("túnel DNS ativo") > tuneisAntes1 &&
                    Shell.executar("ip -4 addr show").contains("10.77.0.2/")
            })
            assertTrue("sessão deve permanecer ativa após revogação", controle.bloqueioAtivo)
            assertEquals("fimUtc da sessão deve ser preservado", fimOriginal, controle.fimUtc)
            assertNull("instagram.com deve continuar bloqueado", resolve("instagram.com"))
            assertNotNull("example.com deve seguir resolvendo", resolve("example.com"))

            // 2) Revogação sem consentimento prévio: alterar appops para default dispara onRevoke do sistema,
            // preserva sessão, exibe aviso e reconecta via diálogo oficial.
            val revogacoesAntes2 = contarLog("VPN revogada")
            Shell.executar("appops set ${ctx.packageName} ACTIVATE_VPN default")
            assertTrue("onRevoke sem consentimento deve fechar túnel mantendo sessão", esperar(25) {
                contarLog("VPN revogada") > revogacoesAntes2 &&
                    !Shell.executar("ip -4 addr show").contains("10.77.0.2/")
            })
            assertTrue("sessão deve permanecer ativa sem consentimento de VPN", controle.bloqueioAtivo)
            assertEquals(fimOriginal, controle.fimUtc)
            assertNotNull("sem consentimento prévio, prepare() deve exigir diálogo", VpnService.prepare(ctx))

            Shell.executar("cmd statusbar expand-notifications")
            try {
                val aviso = device.wait(Until.hasObject(By.textContains("toque para reconectar a VPN")), 10_000)
                Shell.foto("a05-vpn-revogada-notificacao")
                assertTrue("notificação deve oferecer reconexão da VPN", aviso)
            } finally {
                Shell.executar("cmd statusbar collapse")
            }

            ActivityScenario.launch(OrientacaoVpnActivity::class.java).use {
                val seletorReconectar = By.text("Reconectar VPN durante a sessão")
                if (!device.wait(Until.hasObject(seletorReconectar), 8_000)) {
                    device.swipe(360, 950, 360, 350, 10)
                }
                clicar(device, seletorReconectar, 8_000, "botão Reconectar VPN deve aparecer na orientação")

                val seletorOk = By.pkg("com.android.vpndialogs").text(Pattern.compile("OK|Allow|Permitir", Pattern.CASE_INSENSITIVE))
                val abriu = device.wait(Until.hasObject(seletorOk), 10_000)
                Shell.foto("a05-vpn-consentimento-apos-revogacao")
                assertTrue("diálogo oficial de consentimento de VPN deve abrir", abriu)
                clicar(device, seletorOk, 8_000, "botão OK do diálogo de VPN deve responder")

                assertTrue("após consentimento oficial, túnel deve reconectar", esperar(25) {
                    Shell.executar("ip -4 addr show").contains("10.77.0.2/") && resolve("instagram.com") == null
                })
                assertNotNull("example.com deve resolver após reconexão", resolve("example.com"))
                assertEquals(fimOriginal, controle.fimUtc)
            }

            assertTrue("após expirar a sessão, túnel deve desligar", esperar(150) {
                !controle.bloqueioAtivo && !Shell.executar("ip -4 addr show").contains("10.77.0.2/")
            })
            assertFalse(controle.bloqueioAtivo)
            assertNotNull(resolve("instagram.com"))
        } finally {
            try {
                assertTrue("sessão de teste deve expirar antes da limpeza", esperar(150) {
                    controle.tick()
                    !controle.bloqueioAtivo && !Shell.executar("ip -4 addr show").contains("10.77.0.2/")
                })
            } finally {
                if (listaOriginal == null) lista.delete() else lista.writeBytes(listaOriginal)
                Shell.executar("appops set $pacote ACTIVATE_VPN $appOpOriginal")
                if (servicosOriginais == "null" || servicosOriginais.isBlank()) Shell.executar("settings delete $chave")
                else Shell.executar("settings put $chave $servicosOriginais")
                device.pressHome()
            }
        }
    }

    private fun desconectarPeloSistema(device: UiDevice) {
        ctx.startActivity(Intent(Settings.ACTION_VPN_SETTINGS).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
        clicar(device, By.pkg("com.android.settings").text("Foco Dev"), 10_000, "Foco Dev deve aparecer nas configurações de VPN")
        clicar(
            device,
            By.pkg("com.android.settings").text(Pattern.compile("Disconnect|Desconectar", Pattern.CASE_INSENSITIVE)),
            8_000,
            "botão Disconnect deve aparecer no diálogo da VPN",
        )
        device.pressHome()
    }
}

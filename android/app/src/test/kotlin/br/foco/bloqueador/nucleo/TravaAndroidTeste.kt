package br.foco.bloqueador.nucleo

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class TravaAndroidTeste {
    private val decisor = DecisorDeConfiguracoes("br.foco.bloqueador.dev", "Foco (dev)")
    private val settings = "com.android.settings"

    @Test fun telasSensíveisNosDoisIdiomas() {
        val titulos = listOf(
            "Accessibility" to "Acessibilidade",
            "Device admin apps" to "Apps de administrador do dispositivo",
            "Device admin app" to "App de administrador do dispositivo",
            "Device admin" to "Administrador do dispositivo",
            "VPN" to "VPN",
            "Private DNS" to "DNS particular",
            "Select Private DNS mode" to "Selecionar o modo de DNS particular",
            "Developer options" to "Opções do desenvolvedor",
            "Date & time" to "Data e hora",
            "Erase all data (factory reset)" to "Apagar todos os dados (redefinição de fábrica)",
            "Erase all data" to "Apagar todos os dados",
        )
        for ((en, pt) in titulos) for (titulo in listOf(en, pt)) {
            assertTrue(titulo, decisor.bloquear(true, settings, null, titulo, emptySet()))
            assertFalse(titulo, decisor.bloquear(false, settings, null, titulo, emptySet()))
        }
    }

    @Test fun decidePorComponenteConhecidoMesmoSemTexto() {
        val componente = "com.android.settings.Settings\$AccessibilitySettingsActivity"
        assertTrue(decisor.bloquear(true, settings, componente, null, emptySet()))
        assertFalse(decisor.bloquear(false, settings, componente, null, emptySet()))
    }

    @Test fun appInfoExigeIdentidadeDoFoco() {
        val componente = "com.android.settings.applications.InstalledAppDetails"
        assertTrue(decisor.bloquear(true, settings, componente, "App info", setOf("Foco (dev)")))
        assertTrue(decisor.bloquear(true, settings, componente, "Informações do app", setOf("br.foco.bloqueador.dev")))
        assertFalse(decisor.bloquear(false, settings, componente, "App info", setOf("Foco (dev)")))
        assertFalse(decisor.bloquear(true, settings, componente, "App info", setOf("Chrome", "Force stop")))
        assertFalse(decisor.bloquear(true, settings, null, "Apps", setOf("Foco (dev)", "Force stop")))
    }

    @Test fun samsungOneUiEmPortuguesEIngles() {
        for (titulo in listOf("Manutenção do aparelho", "Device care")) {
            assertTrue(decisor.bloquear(true, "com.samsung.android.lool", null, titulo, emptySet()))
            assertFalse(decisor.bloquear(false, "com.samsung.android.lool", null, titulo, emptySet()))
        }
        for (titulo in listOf("Pasta Segura", "Secure Folder")) {
            assertTrue(decisor.bloquear(true, "com.samsung.knox.securefolder", null, titulo, emptySet()))
            assertFalse(decisor.bloquear(false, "com.samsung.knox.securefolder", null, titulo, emptySet()))
        }
        assertTrue(decisor.bloquear(true, "com.samsung.android.lool",
            "com.samsung.android.sm.ui.ram.RamActivity", null, emptySet()))
    }

    @Test fun preservaTelasComunsEPacotesEssenciais() {
        for (titulo in listOf("Configurações", "Apps", "Internet", "Emergency", "Redefinir opções")) {
            assertFalse(decisor.bloquear(true, settings, null, titulo, setOf("VPN", "Acessibilidade")))
        }
        for (pacote in listOf("com.android.dialer", "com.android.emergency", "com.android.launcher3", "com.android.systemui")) {
            assertFalse(decisor.bloquear(true, pacote, null, "VPN", setOf("Foco (dev)")))
        }
    }

    @Test fun bootRestauraApenasQuandoHaSessao() {
        assertTrue(RestauracaoAndroid.deveRestaurar("android.intent.action.BOOT_COMPLETED", true))
        assertTrue(RestauracaoAndroid.deveRestaurar("android.intent.action.QUICKBOOT_POWERON", true))
        assertTrue(RestauracaoAndroid.deveRestaurar("com.htc.intent.action.QUICKBOOT_POWERON", true))
        assertFalse(RestauracaoAndroid.deveRestaurar("android.intent.action.LOCKED_BOOT_COMPLETED", true))
        assertFalse(RestauracaoAndroid.deveRestaurar("android.intent.action.BOOT_COMPLETED", false))
        assertFalse(RestauracaoAndroid.deveRestaurar("pedido.invalido", true))
    }

    @Test fun pedidoDeRemocaoDoAdminSoTemAvisoDuranteSessao() {
        assertEquals(null, RestauracaoAndroid.avisoAoRemoverAdmin(false))
        assertTrue(RestauracaoAndroid.avisoAoRemoverAdmin(true).orEmpty().contains("sessão"))
    }
}

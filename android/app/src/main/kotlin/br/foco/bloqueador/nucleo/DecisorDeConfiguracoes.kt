package br.foco.bloqueador.nucleo

import java.text.Normalizer
import java.util.Locale

/** Regras de tela para os pacotes de Configurações reconhecidos. Textos só contam como títulos. */
class DecisorDeConfiguracoes(private val pacoteFoco: String, rotuloFoco: String) {
    private val identidadesFoco = setOf(normalizar(pacoteFoco), normalizar(rotuloFoco))

    fun bloquear(
        ativa: Boolean,
        pacote: String,
        componente: String?,
        titulo: String?,
        identificadores: Set<String>,
        ultimoAppInfoFoco: Boolean = false,
    ): Boolean {
        if (!ativa || !reconhecePacote(pacote)) return false

        val classe = classeCurta(componente)
        val nome = normalizar(titulo.orEmpty())
        if (nome in titulosForcarParada) {
            return ultimoAppInfoFoco || identificadores.any { normalizar(it) in identidadesFoco }
        }
        if (classe in componentesInfo || nome in titulosInfo) {
            return identificadores.any { normalizar(it) in identidadesFoco }
        }
        if (pacote == SETTINGS && classe in componentesSensíveis) return true
        if (pacote == SETTINGS && nome in titulosSensíveis) return true

        return when (pacote) {
            SETTINGS -> nome in titulosDeviceCare || nome in titulosPastaSegura
            DEVICE_CARE -> classe in componentesDeviceCare || nome in titulosDeviceCare
            PASTA_SEGURA -> classe in componentesPastaSegura || nome in titulosPastaSegura
            else -> false
        }
    }

    fun ehAppInfoDoFoco(pacote: String, componente: String?, titulo: String?, identificadores: Set<String>): Boolean {
        if (pacote != SETTINGS) return false
        val classe = classeCurta(componente)
        val nome = normalizar(titulo.orEmpty())
        return (classe in componentesInfo || nome in titulosInfo) &&
            identificadores.any { normalizar(it) in identidadesFoco }
    }

    fun ehAppInfoDeOutroApp(pacote: String, componente: String?, titulo: String?, identificadores: Set<String>): Boolean {
        if (pacote != SETTINGS) return false
        val classe = classeCurta(componente)
        val nome = normalizar(titulo.orEmpty())
        return (classe in componentesInfo || nome in titulosInfo) &&
            identificadores.isNotEmpty() &&
            identificadores.none { normalizar(it) in identidadesFoco }
    }

    private fun classeCurta(componente: String?): String =
        componente.orEmpty().substringAfterLast('/').substringAfterLast('$').substringAfterLast('.')

    companion object {
        private val marcas = Regex("\\p{M}+")
        private const val SETTINGS = "com.android.settings"
        private const val DEVICE_CARE = "com.samsung.android.lool"
        private const val PASTA_SEGURA = "com.samsung.knox.securefolder"
        fun reconhecePacote(pacote: String) = pacote == SETTINGS || pacote == DEVICE_CARE || pacote == PASTA_SEGURA
        fun ehTituloInfo(texto: String?) = !texto.isNullOrBlank() && normalizar(texto) in titulosInfo

        private val componentesInfo = setOf("AppInfoDashboardActivity", "AppInfoDashboardFragment", "InstalledAppDetails")
        private val titulosInfo = titulos("App info", "Application info", "Informações do app", "Informações do aplicativo")
        private val titulosForcarParada = titulos("Force stop", "Force stop?", "Forçar parada", "Forçar parada?")

        // AOSP e páginas equivalentes no pacote Configurações da One UI.
        private val componentesSensíveis = setOf(
            "AccessibilitySettingsActivity", "AccessibilitySettings", "AccessibilityDetailsSettingsActivity",
            "ToggleAccessibilityServicePreferenceFragment", "DeviceAdminSettingsActivity", "DeviceAdminSettings",
            "DeviceAdminAdd", "VpnSettingsActivity", "VpnSettings", "PrivateDnsSettingsActivity", "PrivateDnsSettings",
            "DevelopmentSettingsDashboardActivity", "DevelopmentSettingsDashboardFragment", "DevelopmentSettings",
            "DateTimeSettingsActivity", "DateTimeSettings", "FactoryResetActivity", "MasterClearActivity",
            "MasterClear", "MasterClearConfirm", "MainClear", "MainClearConfirm", "FactoryReset", "FactoryResetConfirm",
        )
        private val titulosSensíveis = titulos(
            "Accessibility", "Acessibilidade", "Downloaded apps", "Apps transferidos por download",
            "Serviços instalados", "Installed services",
            "Device admin apps", "Device admin app", "Device admin", "Device administrators",
            "Apps de administrador do dispositivo", "App de administrador do dispositivo",
            "Aplicativos de administração do dispositivo", "Administradores do dispositivo", "Administrador do dispositivo",
            "VPN", "Always-on VPN", "VPN sempre ativa",
            "Private DNS", "Select Private DNS mode", "DNS particular", "DNS privado",
            "Selecionar modo de DNS particular", "Selecionar o modo de DNS particular",
            "Developer options", "Opções do desenvolvedor", "Opções de desenvolvedor",
            "Date & time", "Date and time", "Data e hora",
            "Erase all data (factory reset)", "Erase all data",
            "Apagar todos os dados (redefinição de fábrica)", "Apagar todos os dados",
            "Factory data reset", "Factory reset",
            "Redefinição de fábrica", "Restaurar padrão de fábrica", "Restaurar dados de fábrica",
        )

        // One UI: conferir nomes de componentes no aparelho real e ajustar esta tabela.
        private val componentesDeviceCare = setOf("DeviceCareActivity", "SmartManagerDashBoardActivity", "DeviceMaintenanceActivity", "RamActivity", "BatteryActivity")
        private val componentesPastaSegura = setOf("SecureFolderActivity", "SecureFolderSettingsActivity", "KnoxKeyguardActivity")
        private val titulosDeviceCare = titulos("Device care", "Device maintenance", "Battery and device care", "Manutenção do aparelho", "Assistência do aparelho", "Bateria e manutenção do aparelho")
        private val titulosPastaSegura = titulos("Secure Folder", "Pasta Segura")

        private fun titulos(vararg nomes: String) = nomes.map(::normalizar).toSet()
        private fun normalizar(texto: String) = Normalizer.normalize(texto.trim().lowercase(Locale.ROOT), Normalizer.Form.NFD)
            .replace(marcas, "")
    }
}

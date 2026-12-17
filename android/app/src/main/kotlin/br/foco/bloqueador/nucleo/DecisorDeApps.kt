package br.foco.bloqueador.nucleo

import java.time.Instant

sealed interface AcaoApp {
    data object Nada : AcaoApp
    /** Cobrir o app e mostrar "Bloqueado até [ate]". */
    data class Bloquear(val ate: Instant?) : AcaoApp
}

/**
 * A03: dado o pacote que acabou de ganhar a tela, diz se ele deve ser bloqueado agora (sessão ativa e pacote na lista).
 * Nunca bloqueia o próprio app nem as telas do sistema em [ignorados], mesmo que alguém as ponha na lista.
 */
class DecisorDeApps(private val controle: ControleSessao, ignorados: Set<String>) {
    private val essenciais = setOf(
        "com.android.settings", "com.android.systemui", "com.android.phone", "com.android.server.telecom",
        "com.android.emergency", "com.android.dialer", "com.google.android.dialer", "com.samsung.android.dialer",
        "com.android.incallui", "com.samsung.android.incallui", "com.android.permissioncontroller",
        "com.google.android.permissioncontroller", "com.google.android.apps.safetyhub",
    )
    private val ignorados = (ignorados + essenciais).mapNotNull { ItemLista.criar(TipoItem.PACOTE_ANDROID, it)?.valor }.toSet()

    fun aoAbrirJanela(pacote: String?): AcaoApp {
        val p = ItemLista.criar(TipoItem.PACOTE_ANDROID, pacote)?.valor ?: return AcaoApp.Nada
        if (p in ignorados) return AcaoApp.Nada
        if (!controle.bloqueioAtivo) return AcaoApp.Nada
        return if (controle.lista().bloqueiaPacote(p)) AcaoApp.Bloquear(controle.fimUtc) else AcaoApp.Nada
    }
}

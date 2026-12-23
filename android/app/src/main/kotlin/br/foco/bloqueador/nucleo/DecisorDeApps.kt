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
 * Camada 4: apps de pornografia na lista SEMPRE são bloqueados, ignorando qualquer cota.
 */
class DecisorDeApps(
    private val controle: ControleSessao,
    ignorados: Set<String>,
    pacoteProprio: String? = null,
    private val janelaDeduplicacaoMs: Long = 300L,
    private val agoraMs: () -> Long = { 0L },
) {
    companion object {
        val ESSENCIAIS = setOf(
            "com.android.settings", "com.android.systemui", "com.android.phone", "com.android.server.telecom",
            "com.android.emergency", "com.android.dialer", "com.google.android.dialer", "com.samsung.android.dialer",
            "com.android.incallui", "com.samsung.android.incallui", "com.android.permissioncontroller",
            "com.google.android.permissioncontroller", "com.google.android.apps.safetyhub",
        )
    }

    private val ignorados = (ignorados + ESSENCIAIS).mapNotNull { ItemLista.criar(TipoItem.PACOTE_ANDROID, it)?.valor }.toSet()
    private val proprioNormalizado = ItemLista.criar(TipoItem.PACOTE_ANDROID, pacoteProprio)?.valor
    private var ultimoBloqueioPacote: String? = null
    private var ultimoBloqueioMs: Long = -1L

    @Synchronized
    fun aoAbrirJanela(pacote: String?, ignorarDeduplicacao: Boolean = false): AcaoApp {
        val p = ItemLista.criar(TipoItem.PACOTE_ANDROID, pacote)?.valor ?: return AcaoApp.Nada
        if (p != ultimoBloqueioPacote && p != proprioNormalizado) ultimoBloqueioPacote = null
        if (p in ignorados || DecisorDeConfiguracoes.reconhecePacote(p)) return AcaoApp.Nada
        if (!controle.bloqueioAtivo) {
            ultimoBloqueioPacote = null
            return AcaoApp.Nada
        }
        val lista = controle.lista()
        if (!lista.bloqueiaPacote(p)) return AcaoApp.Nada
        // Pornografia vence sempre; outros apps respeitam cota ativa.
        if (!ClassificadorPornografia.ehPacotePornografia(p) && controle.excecoesCotaAtivas().permitePacote(p)) {
            ultimoBloqueioPacote = null
            return AcaoApp.Nada
        }
        val agora = agoraMs()
        if (!ignorarDeduplicacao && janelaDeduplicacaoMs > 0 && p == ultimoBloqueioPacote &&
            ultimoBloqueioMs >= 0 && (agora - ultimoBloqueioMs) in 0 until janelaDeduplicacaoMs
        ) {
            return AcaoApp.Nada
        }
        ultimoBloqueioPacote = p
        ultimoBloqueioMs = agora
        return AcaoApp.Bloquear(controle.fimUtc)
    }
}

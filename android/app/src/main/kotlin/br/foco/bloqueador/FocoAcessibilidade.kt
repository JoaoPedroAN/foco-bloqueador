package br.foco.bloqueador

import android.accessibilityservice.AccessibilityService
import android.content.Intent
import android.view.accessibility.AccessibilityEvent
import br.foco.bloqueador.nucleo.AcaoApp
import br.foco.bloqueador.nucleo.DecisorDeApps

/**
 * A03: ouve a mudança de janela. Se o app que ganhou a tela está na lista e há sessão, manda para o início e mostra
 * a tela de bloqueio. Só olha o nome do pacote (não lê o conteúdo das telas).
 */
class FocoAcessibilidade : AccessibilityService() {
    private val decisor by lazy {
        DecisorDeApps(
            ControleGlobal.obter(this),
            ignorados = setOf(packageName, "com.android.systemui", "android"),
        )
    }

    override fun onAccessibilityEvent(evento: AccessibilityEvent?) {
        if (evento?.eventType != AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED) return
        val acao = decisor.aoAbrirJanela(evento.packageName?.toString())
        if (acao is AcaoApp.Bloquear) {
            performGlobalAction(GLOBAL_ACTION_HOME)
            startActivity(
                Intent(this, BloqueioActivity::class.java)
                    .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP),
            )
        }
    }

    override fun onInterrupt() {}
}

package br.foco.bloqueador

import android.accessibilityservice.AccessibilityService
import android.content.Intent
import android.os.SystemClock
import android.view.accessibility.AccessibilityEvent
import br.foco.bloqueador.nucleo.AcaoApp
import br.foco.bloqueador.nucleo.DecisorDeApps

/**
 * A03: ouve a mudança de janela. Se o app que ganhou a tela está na lista e há sessão, mostra
 * a tela de bloqueio. Só olha o nome do pacote (não lê o conteúdo das telas).
 */
class FocoAcessibilidade : AccessibilityService() {
    private val decisor by lazy {
        val controle = ControleGlobal.obter(this)
        if (controle.bloqueioAtivo) controle.lista()
        DecisorDeApps(
            controle,
            ignorados = setOfNotNull(
                packageName,
                getSystemService(android.telecom.TelecomManager::class.java)?.defaultDialerPackage,
                Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME)
                    .resolveActivity(packageManager)?.packageName,
            ),
            pacoteProprio = packageName,
            agoraMs = { SystemClock.uptimeMillis() },
        )
    }

    override fun onServiceConnected() {
        decisor
        BloqueioActivity.prepararRecursos(this)
    }

    override fun onAccessibilityEvent(evento: AccessibilityEvent?) {
        if (evento?.eventType != AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED) return
        val recebidoNs = if (BuildConfig.EH_DEV) SystemClock.elapsedRealtimeNanos() else 0L
        val acao = decisor.aoAbrirJanela(evento.packageName?.toString())
        if (acao is AcaoApp.Bloquear) {
            if (BuildConfig.EH_DEV) android.util.Log.i("A03Prova",
                "eventoMs=${evento.eventTime} recebidoNs=$recebidoNs decisaoMs=${SystemClock.uptimeMillis()} decisaoNs=${SystemClock.elapsedRealtimeNanos()}")
            startActivity(
                Intent(this, BloqueioActivity::class.java)
                    .addFlags(Intent.FLAG_ACTIVITY_NO_ANIMATION or Intent.FLAG_ACTIVITY_NEW_TASK),
            )
        }
    }

    override fun onInterrupt() {}
}

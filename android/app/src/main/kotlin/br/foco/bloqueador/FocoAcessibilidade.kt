package br.foco.bloqueador

import android.accessibilityservice.AccessibilityService
import android.content.Intent
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.util.Log
import android.view.accessibility.AccessibilityEvent
import android.view.accessibility.AccessibilityNodeInfo
import android.view.accessibility.AccessibilityWindowInfo
import br.foco.bloqueador.nucleo.AcaoApp
import br.foco.bloqueador.nucleo.DecisorDeConfiguracoes
import br.foco.bloqueador.nucleo.DecisorDeApps
import br.foco.bloqueador.nucleo.DecisorDeUrl
import br.foco.bloqueador.nucleo.Navegadores

/** Cobre apps da lista e, durante a sessão, endereços bloqueados nos navegadores da tabela. */
class FocoAcessibilidade : AccessibilityService() {
    private val controle by lazy { ControleGlobal.obter(this) }
    private val decisor by lazy {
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

    private val leitorConfiguracoes = lazy { LeitorConfiguracoes(this, { controle.bloqueioAtivo }, ::janelaAplicativaAtiva) }

    private data class JanelaNavegador(val pacote: String, val id: Int, val idsDaBarra: List<String>)

    private val decisorDeUrl by lazy { DecisorDeUrl(controle, SystemClock::uptimeMillis) }
    private val ui = Handler(Looper.getMainLooper())
    private var janelaPendente: JanelaNavegador? = null
    private val verificarBarra = Runnable {
        val janela = janelaPendente
        janelaPendente = null
        if (janela != null && controle.bloqueioAtivo && enderecoBloqueado(janela) && controle.bloqueioAtivo) {
            if (BuildConfig.EH_DEV) Log.i("A04Prova", "decisão de bloqueio pela barra de endereço")
            abrirTelaDeBloqueio()
        }
    }

    override fun onServiceConnected() {
        decisor
        BloqueioActivity.prepararRecursos(this)
    }

    override fun onAccessibilityEvent(evento: AccessibilityEvent?) {
        evento ?: return
        val tipo = evento.eventType
        if (tipo != AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED &&
            tipo != AccessibilityEvent.TYPE_WINDOW_CONTENT_CHANGED
        ) return
        val pacote = evento.packageName?.toString() ?: return
        if (tipo == AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED) {
            val recebidoNs = if (BuildConfig.EH_DEV) SystemClock.elapsedRealtimeNanos() else 0L
            if (decisor.aoAbrirJanela(pacote) is AcaoApp.Bloquear) {
                val decisaoNs = if (BuildConfig.EH_DEV) SystemClock.elapsedRealtimeNanos() else 0L
                abrirTelaDeBloqueio()
                cancelarLeitura()
                if (BuildConfig.EH_DEV) Log.i("A03Prova",
                    "eventoMs=${evento.eventTime} recebidoNs=$recebidoNs decisaoMs=${SystemClock.uptimeMillis()} decisaoNs=$decisaoNs")
                return
            }
            val navegador = decisorDeUrl.navegadorAtivo ?: janelaPendente?.pacote
            if (navegador != null && navegador != pacote && janelaAplicativaAtiva(evento.windowId)) {
                cancelarLeitura()
                decisorDeUrl.aoMudarJanela(pacote)
            }
        }
        if (DecisorDeConfiguracoes.reconhecePacote(pacote)) {
            if (controle.bloqueioAtivo) {
                leitorConfiguracoes.value.receber(evento, pacote) {
                    if (controle.bloqueioAtivo) {
                        if (BuildConfig.EH_DEV) Log.i("A05Prova", "tela de Configurações bloqueada")
                        abrirTelaDeBloqueio()
                    }
                }
            } else if (leitorConfiguracoes.isInitialized()) {
                leitorConfiguracoes.value.cancelar()
            }
            return
        }
        val idsDaBarra = Navegadores.idsDaBarra(pacote)
        if (idsDaBarra.isEmpty() || !controle.bloqueioAtivo) return
        // Agrupar a rajada de eventos da página sem adiar a leitura a cada novo evento.
        if (janelaPendente == null) ui.postDelayed(verificarBarra, 150L)
        janelaPendente = JanelaNavegador(pacote, evento.windowId, idsDaBarra)
    }

    @Suppress("DEPRECATION")
    private fun janelaAplicativaAtiva(id: Int): Boolean {
        val abertas = windows
        return try {
            abertas.any { it.isActive && it.type == AccessibilityWindowInfo.TYPE_APPLICATION && it.id == id }
        } finally {
            if (Build.VERSION.SDK_INT < 33) abertas.forEach { it.recycle() }
        }
    }

    private fun enderecoBloqueado(janela: JanelaNavegador): Boolean {
        // Checar a janela ativa pelos metadados antes de pedir qualquer nó. O evento pode ser antigo.
        if (!janelaAplicativaAtiva(janela.id) || !controle.bloqueioAtivo) return false
        val raiz = rootInActiveWindow ?: return false
        return try {
            if (raiz.windowId != janela.id || raiz.packageName?.toString() != janela.pacote) return false
            decisorDeUrl.aoMudarJanela(janela.pacote)
            janela.idsDaBarra.any { id ->
                controle.bloqueioAtivo &&
                    verificarNos(janela.pacote, raiz.findAccessibilityNodeInfosByViewId(id).orEmpty())
            }
        } finally {
            reciclar(raiz)
        }
    }

    private fun verificarNos(pacote: String, nos: List<AccessibilityNodeInfo>): Boolean = try {
        nos.any { no ->
            no.isVisibleToUser && !no.isPassword && !(no.isEditable && no.isFocused) &&
                decisorDeUrl.deveBloquear(pacote, no.text?.toString())
        }
    } finally {
        nos.forEach(::reciclar)
    }

    @Suppress("DEPRECATION")
    private fun reciclar(no: AccessibilityNodeInfo) {
        if (Build.VERSION.SDK_INT < 33) no.recycle()
    }

    private fun abrirTelaDeBloqueio() {
        startActivity(
            Intent(this, BloqueioActivity::class.java)
                .addFlags(Intent.FLAG_ACTIVITY_NO_ANIMATION or Intent.FLAG_ACTIVITY_NEW_TASK),
        )
    }

    private fun cancelarLeitura() {
        if (janelaPendente == null) return
        janelaPendente = null
        ui.removeCallbacks(verificarBarra)
    }

    override fun onInterrupt() {
        cancelarLeitura()
        if (leitorConfiguracoes.isInitialized()) leitorConfiguracoes.value.cancelar()
        decisorDeUrl.aoMudarJanela(null)
    }

    override fun onDestroy() {
        cancelarLeitura()
        if (leitorConfiguracoes.isInitialized()) leitorConfiguracoes.value.cancelar()
        super.onDestroy()
    }
}

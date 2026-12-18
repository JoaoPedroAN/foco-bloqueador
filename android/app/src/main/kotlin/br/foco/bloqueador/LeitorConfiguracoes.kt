package br.foco.bloqueador

import android.accessibilityservice.AccessibilityService
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.view.accessibility.AccessibilityEvent
import android.view.accessibility.AccessibilityNodeInfo
import br.foco.bloqueador.nucleo.DecisorDeConfiguracoes

/** Lê somente a janela de Configurações que disparou o evento, enquanto a sessão estiver ativa. */
internal class LeitorConfiguracoes(
    private val servico: AccessibilityService,
    private val ativa: () -> Boolean,
    private val janelaAtiva: (Int) -> Boolean,
) {
    private data class Tela(val id: Int, val pacote: String, val componente: String?, val tituloDoEvento: String?)
    private data class No(val item: AccessibilityNodeInfo, val naBarra: Boolean = false)

    private val ui = Handler(Looper.getMainLooper())
    private val decisor = DecisorDeConfiguracoes(servico.packageName, servico.getString(R.string.app_name))
    private var tela: Tela? = null
    private var pendente: Runnable? = null

    fun receber(evento: AccessibilityEvent, pacote: String, bloquear: () -> Unit) {
        if (!ativa() || !janelaAtiva(evento.windowId)) return
        val anterior = tela?.takeIf { it.id == evento.windowId && it.pacote == pacote }
        val classe = evento.className?.toString()
        val navegacao = evento.eventType == AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED &&
            (classe?.startsWith("com.android.settings.") == true || classe?.startsWith("com.samsung.") == true ||
                classe == "android.app.Dialog" || classe == "android.app.AlertDialog")
        tela = if (navegacao) {
            Tela(evento.windowId, pacote, classe, evento.text.firstOrNull()?.toString())
        } else {
            anterior ?: Tela(evento.windowId, pacote, null, null)
        }

        // Rajadas de mudanças de layout de Configurações geram apenas uma consulta à árvore.
        if (pendente != null) return
        val tarefa = Runnable {
            pendente = null
            val atual = tela ?: return@Runnable
            if (ativa() && janelaAtiva(atual.id) && sensivel(atual) && ativa()) {
                tela = null
                bloquear()
            }
        }
        pendente = tarefa
        ui.postDelayed(tarefa, 100L)
    }

    fun cancelar() {
        pendente?.let { ui.removeCallbacks(it) }
        pendente = null
        tela = null
    }

    private fun sensivel(tela: Tela): Boolean {
        val raiz = servico.rootInActiveWindow ?: return false
        val fila = ArrayDeque<No>()
        fila.add(No(raiz))
        try {
            if (raiz.windowId != tela.id || raiz.packageName?.toString() != tela.pacote) return false
            val titulos = linkedSetOf(tela.tituloDoEvento, raiz.paneTitle?.toString(), null)
            val identidades = mutableSetOf<String>()
            var textosSemId = 0
            var restantes = 180
            while (fila.isNotEmpty() && restantes-- > 0 && ativa()) {
                val (no, herdouBarra) = fila.removeFirst()
                try {
                    if (!no.isVisibleToUser || no.isPassword || no.isEditable) continue
                    val id = no.viewIdResourceName?.substringAfterLast('/') ?: ""
                    val naBarra = herdouBarra || id in BARRAS
                    no.paneTitle?.toString()?.let(titulos::add)
                    val texto = no.text?.toString()
                    if (naBarra || id in TITULOS || no.isHeading || (id.isEmpty() && DecisorDeConfiguracoes.ehTituloInfo(texto))) {
                        texto?.let(titulos::add)
                    }
                    if (texto != null && (id in IDENTIDADE || no.isHeading || (id.isEmpty() && textosSemId++ < 15))) {
                        identidades.add(texto)
                    }
                    for (i in 0 until minOf(no.childCount, restantes - fila.size)) {
                        no.getChild(i)?.let { fila.add(No(it, naBarra)) }
                    }
                } finally {
                    reciclar(no)
                }
            }
            return titulos.any { decisor.bloquear(ativa(), tela.pacote, tela.componente, it, identidades) }
        } finally {
            fila.forEach { reciclar(it.item) }
        }
    }

    @Suppress("DEPRECATION")
    private fun reciclar(no: AccessibilityNodeInfo) {
        if (Build.VERSION.SDK_INT < 33) no.recycle()
    }

    companion object {
        private val BARRAS = setOf("action_bar", "toolbar", "collapsing_toolbar", "collapsing_toolbar_layout")
        private val TITULOS = setOf("action_bar_title", "alertTitle", "collapsing_toolbar_title", "app_bar_title")
        private val IDENTIDADE = setOf("entity_header_title", "app_name", "application_name", "header_label")
    }
}

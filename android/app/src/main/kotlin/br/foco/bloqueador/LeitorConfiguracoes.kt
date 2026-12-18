package br.foco.bloqueador

import android.accessibilityservice.AccessibilityService
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.view.accessibility.AccessibilityEvent
import android.view.accessibility.AccessibilityNodeInfo
import br.foco.bloqueador.nucleo.DecisorDeConfiguracoes
import br.foco.bloqueador.nucleo.ExtratorConfiguracoes
import br.foco.bloqueador.nucleo.NoTela

/** Lê somente a janela de Configurações que disparou o evento, enquanto a sessão estiver ativa. */
internal class LeitorConfiguracoes(
    private val servico: AccessibilityService,
    private val ativa: () -> Boolean,
    private val janelaAtiva: (Int) -> Boolean,
) {
    private data class Tela(val id: Int, val pacote: String, val componente: String?, val tituloDoEvento: String?)

    private class NoAcessibilidade(
        private val no: AccessibilityNodeInfo,
        private val abertos: MutableList<AccessibilityNodeInfo>,
    ) : NoTela {
        init {
            abertos.add(no)
        }

        override val texto: String? get() = no.text?.toString()
        override val viewId: String get() = no.viewIdResourceName?.substringAfterLast('/') ?: ""
        override val paneTitle: String? get() = no.paneTitle?.toString()
        override val visivel: Boolean get() = no.isVisibleToUser
        override val senha: Boolean get() = no.isPassword
        override val editavel: Boolean get() = no.isEditable
        override val clicavel: Boolean get() = no.isClickable
        override val ehCabecalho: Boolean get() = no.isHeading
        override val ehColecao: Boolean get() = no.collectionInfo != null
        override val quantidadeFilhos: Int get() = no.childCount

        override fun filho(indice: Int): NoTela? =
            no.getChild(indice)?.let { NoAcessibilidade(it, abertos) }
    }

    private val ui = Handler(Looper.getMainLooper())
    private val extrator = ExtratorConfiguracoes(DecisorDeConfiguracoes(servico.packageName, servico.getString(R.string.app_name)))
    private var tela: Tela? = null
    private var pendente: Runnable? = null

    fun receber(evento: AccessibilityEvent, pacote: String, bloquear: () -> Unit) {
        if (!ativa() || !janelaAtiva(evento.windowId)) return
        val anterior = tela?.takeIf { it.id == evento.windowId && it.pacote == pacote }
        val classe = evento.className?.toString()
        val navegacao = evento.eventType == AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED &&
            (classe?.startsWith("com.android.settings.") == true || classe?.startsWith("com.samsung.") == true ||
                classe == "android.app.Dialog" || classe == "android.app.AlertDialog" ||
                classe == "androidx.appcompat.app.AlertDialog")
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
        extrator.limparContexto()
    }

    private fun sensivel(atual: Tela): Boolean {
        val abertos = mutableListOf<AccessibilityNodeInfo>()
        try {
            return extrator.telaSensivel(
                ativa = { ativa() && janelaAtiva(atual.id) },
                pacote = atual.pacote,
                componente = atual.componente,
                tituloDoEvento = atual.tituloDoEvento,
                obterRaiz = {
                    val raiz = servico.rootInActiveWindow ?: return@telaSensivel null
                    if (raiz.windowId != atual.id || raiz.packageName?.toString() != atual.pacote) {
                        abertos.add(raiz)
                        return@telaSensivel null
                    }
                    NoAcessibilidade(raiz, abertos)
                },
            )
        } finally {
            abertos.forEach(::reciclar)
        }
    }

    @Suppress("DEPRECATION")
    private fun reciclar(no: AccessibilityNodeInfo) {
        if (Build.VERSION.SDK_INT < 33) no.recycle()
    }
}

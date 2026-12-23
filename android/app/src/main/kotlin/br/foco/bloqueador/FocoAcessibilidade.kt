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
import br.foco.bloqueador.nucleo.ClassificadorPornografia
import br.foco.bloqueador.nucleo.DecisorDeApps
import br.foco.bloqueador.nucleo.DecisorDeConfiguracoes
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
        if (janela != null && controle.bloqueioAtivo) {
            val host = enderecoBloqueado(janela, ignorarDeduplicacao = false)
            if (host != null && controle.bloqueioAtivo) {
                if (BuildConfig.EH_DEV) Log.i("A04Prova", "decisão de bloqueio pela barra de endereço")
                abrirTelaDeBloqueio(pacote = null, dominio = host)
            }
        }
    }

    override fun onServiceConnected() {
        decisor
        BloqueioActivity.prepararRecursos(this)
        ControleGlobal.registrarReavaliacaoAcessibilidade(::reavaliarTelaAtual)
    }

    /**
     * Reavalia imediatamente o app ou navegador em primeiro plano (ex.: quando uma cota diária expira ou é pausada),
     * ignorando janelas de deduplicação para cobrir a tela em < 1 s mesmo sem troca de janela.
     */
    internal fun reavaliarTelaAtual() {
        ui.post {
            if (!controle.bloqueioAtivo) return@post
            val raiz = rootInActiveWindow ?: return@post
            try {
                val pacote = raiz.packageName?.toString() ?: return@post
                if (decisor.aoAbrirJanela(pacote, ignorarDeduplicacao = true) is AcaoApp.Bloquear) {
                    abrirTelaDeBloqueio(pacote = pacote, dominio = null)
                    cancelarLeitura()
                    return@post
                }
                val idsDaBarra = Navegadores.idsDaBarra(pacote)
                if (idsDaBarra.isNotEmpty()) {
                    decisorDeUrl.aoMudarJanela(pacote)
                    val janela = JanelaNavegador(pacote, raiz.windowId, idsDaBarra)
                    val host = buscarHostBloqueadoNaRaiz(janela, raiz, ignorarDeduplicacao = true)
                    if (host != null && controle.bloqueioAtivo) {
                        abrirTelaDeBloqueio(pacote = null, dominio = host)
                    }
                }
            } finally {
                reciclar(raiz)
            }
        }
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
                abrirTelaDeBloqueio(pacote = pacote, dominio = null)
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
                        // Nunca enviar pacote/domínio para Configurações: BloqueioActivity jamais oferece cota.
                        abrirTelaDeBloqueio(pacote = null, dominio = null)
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

    private fun enderecoBloqueado(janela: JanelaNavegador, ignorarDeduplicacao: Boolean): String? {
        // Checar a janela ativa pelos metadados antes de pedir qualquer nó. O evento pode ser antigo.
        if (!janelaAplicativaAtiva(janela.id) || !controle.bloqueioAtivo) return null
        val raiz = rootInActiveWindow ?: return null
        return try {
            if (raiz.windowId != janela.id || raiz.packageName?.toString() != janela.pacote) return null
            decisorDeUrl.aoMudarJanela(janela.pacote)
            buscarHostBloqueadoNaRaiz(janela, raiz, ignorarDeduplicacao)
        } finally {
            reciclar(raiz)
        }
    }

    private fun buscarHostBloqueadoNaRaiz(
        janela: JanelaNavegador,
        raiz: AccessibilityNodeInfo,
        ignorarDeduplicacao: Boolean,
    ): String? {
        for (id in janela.idsDaBarra) {
            if (!controle.bloqueioAtivo) return null
            val nos = raiz.findAccessibilityNodeInfosByViewId(id).orEmpty()
            if (BuildConfig.EH_DEV && id.endsWith(":id/composable_toolbar")) Log.d("A04Prova", "barras nativas=${nos.size}")
            val encontrado = if (id == "org.mozilla.firefox:id/composable_toolbar") {
                try {
                    nos.firstNotNullOfOrNull { barraFirefox(janela, it, 0, ignorarDeduplicacao) }
                } finally {
                    nos.forEach(::reciclar)
                }
            } else {
                verificarNos(janela.pacote, nos, ignorarDeduplicacao)
            }
            if (encontrado != null) return encontrado
        }
        return null
    }

    // A tag Compose não é um ID XML. Procurar só dentro da barra nativa conhecida.
    private fun barraFirefox(
        janela: JanelaNavegador,
        no: AccessibilityNodeInfo,
        nivel: Int,
        ignorarDeduplicacao: Boolean,
    ): String? {
        if (no.windowId != janela.id || no.packageName?.toString() != janela.pacote ||
            !no.isVisibleToUser || no.isPassword || no.isEditable || !controle.bloqueioAtivo) return null
        if (BuildConfig.EH_DEV) Log.d("A04Prova", "nível=$nivel filhos=${no.childCount}")
        if (Navegadores.barraCompose(janela.pacote, no.viewIdResourceName)) {
            if (BuildConfig.EH_DEV) Log.d("A04Prova", "barra Compose identificada; sufixo=" +
                (no.contentDescription?.toString()?.trim()?.endsWith(". Search or enter address") == true))
            if (no.className?.toString() != "android.view.View") return null
            return decisorDeUrl.verificarBloqueio(
                janela.pacote,
                Navegadores.enderecoFirefox(no.contentDescription?.toString()),
                ignorarDeduplicacao,
            )
        }
        if (nivel >= 5 || (nivel > 0 && !no.viewIdResourceName.isNullOrEmpty())) return null
        // Firefox 162: quatro contêineres anônimos no primeiro ramo; endereço no índice 1.
        val filho = no.getChild(if (nivel == 4) 1 else 0) ?: return null
        return try {
            barraFirefox(janela, filho, nivel + 1, ignorarDeduplicacao)
        } finally {
            reciclar(filho)
        }
    }

    private fun verificarNos(
        pacote: String,
        nos: List<AccessibilityNodeInfo>,
        ignorarDeduplicacao: Boolean,
    ): String? = try {
        nos.firstNotNullOfOrNull { no ->
            if (no.isVisibleToUser && !no.isPassword && !(no.isEditable && no.isFocused)) {
                decisorDeUrl.verificarBloqueio(pacote, no.text?.toString(), ignorarDeduplicacao)
            } else {
                null
            }
        }
    } finally {
        nos.forEach(::reciclar)
    }

    @Suppress("DEPRECATION")
    private fun reciclar(no: AccessibilityNodeInfo) {
        if (Build.VERSION.SDK_INT < 33) no.recycle()
    }

    private fun abrirTelaDeBloqueio(pacote: String?, dominio: String?) {
        val intent = Intent(this, BloqueioActivity::class.java)
            .addFlags(Intent.FLAG_ACTIVITY_NO_ANIMATION or Intent.FLAG_ACTIVITY_NEW_TASK)
        val pornoExternos = controle.dominiosPornoExternosAtuais()
        if (!pacote.isNullOrBlank() && !ClassificadorPornografia.ehPacotePornografia(pacote)) {
            intent.putExtra(BloqueioActivity.EXTRA_PACOTE, pacote)
        }
        if (!dominio.isNullOrBlank() && !ClassificadorPornografia.ehDominioProibidoParaCota(dominio, pornoExternos)) {
            intent.putExtra(BloqueioActivity.EXTRA_DOMINIO, dominio)
        }
        startActivity(intent)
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
        ControleGlobal.registrarReavaliacaoAcessibilidade(null)
        cancelarLeitura()
        if (leitorConfiguracoes.isInitialized()) leitorConfiguracoes.value.cancelar()
        super.onDestroy()
    }
}

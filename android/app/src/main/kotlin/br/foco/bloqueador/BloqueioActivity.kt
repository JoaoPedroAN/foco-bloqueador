package br.foco.bloqueador

import android.app.Activity
import android.content.Context
import android.content.Intent
import android.graphics.Color
import android.graphics.HardwareRenderer
import android.graphics.PixelFormat
import android.graphics.RenderNode
import android.media.ImageReader
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.util.Log
import android.view.ContextThemeWrapper
import android.view.Gravity
import android.view.View
import android.widget.Button
import android.widget.LinearLayout
import android.widget.TextView
import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter

/** Tela "Bloqueado até HH:MM" que cobre o app bloqueado (A03). Fecha sozinha quando a sessão acaba. */
class BloqueioActivity : Activity() {
    companion object {
        private val FORMATO_HORA = DateTimeFormatter.ofPattern("HH:mm")
        private const val VOLTAR = "Voltar ao início"
        private var preparacaoIniciada = false

        // O serviço chama na thread principal. A preparação fora da tela roda uma vez por processo.
        fun prepararRecursos(contexto: Context) {
            if (preparacaoIniciada) return
            preparacaoIniciada = true
            val tema = ContextThemeWrapper(contexto, R.style.TemaBloqueio)
            val fundo = contexto.getColor(R.color.fundo_bloqueio)
            val titulo = criarTitulo(tema).apply { text = "Bloqueado até 00:00" }
            val botao = criarBotao(tema)
            val raiz = LinearLayout(tema).apply {
                orientation = LinearLayout.VERTICAL
                gravity = Gravity.CENTER
                addView(titulo)
                addView(botao)
                measure(
                    View.MeasureSpec.makeMeasureSpec(720, View.MeasureSpec.EXACTLY),
                    View.MeasureSpec.makeMeasureSpec(1280, View.MeasureSpec.EXACTLY),
                )
                layout(0, 0, 720, 1280)
            }
            val no = RenderNode("Foco").apply {
                setPosition(0, 0, 720, 1280)
                val canvas = beginRecording()
                try {
                    canvas.drawColor(fundo)
                    raiz.draw(canvas)
                } finally {
                    endRecording()
                }
            }
            FORMATO_HORA.format(Instant.EPOCH.atZone(ZoneId.systemDefault()))
            Thread({
                try {
                    prepararRenderizador(no, 720, 1280)
                } catch (e: RuntimeException) {
                    Log.w("FocoBloqueio", "O renderizador será inicializado pela janela", e)
                }
            }, "foco-render").start()
        }

        /** Inicializa a RenderThread e a rasterização do texto e botão antes da primeira janela. */
        private fun prepararRenderizador(no: RenderNode, largura: Int, altura: Int) {
            ImageReader.newInstance(largura, altura, PixelFormat.RGBA_8888, 1).use { destino ->
                val renderer = HardwareRenderer()
                try {
                    renderer.setOpaque(true)
                    renderer.setSurface(destino.surface)
                    renderer.setContentRoot(no)
                    val resultado = renderer.createRenderRequest().setWaitForPresent(true).syncAndDraw()
                    destino.acquireNextImage()?.close()
                    if (BuildConfig.EH_DEV) {
                        Log.i("A03Prova", "renderPreparadoNs=${SystemClock.elapsedRealtimeNanos()} renderResultado=$resultado")
                    }
                } finally {
                    renderer.destroy()
                }
            }
        }

        private fun criarTitulo(contexto: Context) = TextView(contexto, null, 0).apply {
            textSize = 26f
            setTextColor(Color.WHITE)
            gravity = Gravity.CENTER
        }

        private fun criarBotao(contexto: Context) = Button(contexto, null, 0).apply {
            setTextColor(Color.WHITE)
            text = VOLTAR
            setPadding(48, 24, 48, 24)
            minHeight = (48 * resources.displayMetrics.density).toInt()
        }
    }

    private val ui = Handler(Looper.getMainLooper())
    private lateinit var titulo: TextView

    private val verificar = object : Runnable {
        override fun run() {
            val c = ControleGlobal.obter(this@BloqueioActivity)
            if (!c.bloqueioAtivo) { finish(); return }
            val novo = textoAte()
            if (titulo.text.toString() != novo) titulo.text = novo
            ui.postDelayed(this, 1000)
        }
    }

    private fun textoAte(): String {
        val fim = ControleGlobal.obter(this).fimUtc ?: return "Bloqueado"
        return "Bloqueado até " + FORMATO_HORA.format(fim.atZone(ZoneId.systemDefault()))
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        if (BuildConfig.EH_DEV) Log.i("A03Prova", "bloqueioCreateNs=${SystemClock.elapsedRealtimeNanos()}")
        super.onCreate(savedInstanceState)
        if (android.os.Build.VERSION.SDK_INT >= 33) {
            onBackInvokedDispatcher.registerOnBackInvokedCallback(
                android.window.OnBackInvokedDispatcher.PRIORITY_DEFAULT,
            ) { irParaInicio() }
        }
        titulo = criarTitulo(this)
        val voltar = criarBotao(this).apply { setOnClickListener { irParaInicio() } }
        setContentView(LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; gravity = Gravity.CENTER
            addView(titulo)
            addView(voltar)
        })
    }

    override fun onResume() {
        if (BuildConfig.EH_DEV) Log.i("A03Prova", "bloqueioResumeNs=${SystemClock.elapsedRealtimeNanos()}")
        super.onResume()
        if (!ControleGlobal.obter(this).bloqueioAtivo) {
            finish()
            return
        }
        val novo = textoAte()
        if (titulo.text.toString() != novo) titulo.text = novo
        ui.postDelayed(verificar, 1000)
    }
    override fun onPause() { ui.removeCallbacks(verificar); super.onPause() }

    @Deprecated("Voltar leva ao início, não ao app bloqueado")
    override fun onBackPressed() = irParaInicio()

    private fun irParaInicio() {
        startActivity(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
        finish()
    }
}

package br.foco.bloqueador

import android.app.Activity
import android.content.Context
import android.content.Intent
import android.graphics.Color
import android.graphics.HardwareRenderer
import android.graphics.PixelFormat
import android.graphics.RenderNode
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.media.ImageReader
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.util.Log
import android.view.ContextThemeWrapper
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.Button
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.Locale

/**
 * Tela "Bloqueado até HH:MM" que cobre o app bloqueado (A03). Fecha sozinha quando a sessão acaba.
 * Usa Views nativas com a paleta Visual B (PaletaEscuroB) para abertura instantânea (< 1 s)
 * e compatibilidade direta com a verificação de TextView nos testes instrumentados.
 *
 * Para alvos elegíveis não-pornografia com cota configurada, oferece o botão nativo
 * "Usar cota (MM:SS restantes)". Para Configurações e pornografia, o botão permanece GONE.
 */
class BloqueioActivity : Activity() {
    companion object {
        const val EXTRA_PACOTE = "extra_pacote"
        const val EXTRA_DOMINIO = "extra_dominio"
        private val FORMATO_HORA = DateTimeFormatter.ofPattern("HH:mm")
        private const val VOLTAR = "Voltar ao início"
        private val COR_FUNDO = Color.parseColor("#15171A")
        private val COR_CARD = Color.parseColor("#202327")
        private val COR_CARD2 = Color.parseColor("#292D32")
        private val COR_BORDA = Color.parseColor("#383C40")
        private val COR_TEXTO = Color.parseColor("#E9EAEE")
        private val COR_SECUNDARIO = Color.parseColor("#ACB3BF")
        private val COR_DESTAQUE = Color.parseColor("#D4EE5E")
        private val COR_TEXTO_DESTAQUE = Color.parseColor("#1C1E24")
        private var preparacaoIniciada = false

        private fun dp(contexto: Context, valor: Int): Int =
            (valor * contexto.resources.displayMetrics.density).toInt()

        // O serviço chama na thread principal. A preparação fora da tela roda uma vez por processo.
        fun prepararRecursos(contexto: Context) {
            if (preparacaoIniciada) return
            preparacaoIniciada = true
            val tema = ContextThemeWrapper(contexto, R.style.TemaBloqueio)
            val fundo = contexto.getColor(R.color.fundo_bloqueio)
            val titulo = criarTitulo(tema).apply { text = "Bloqueado até 00:00" }
            val botao = criarBotao(tema)
            val botaoCota = criarBotaoCota(tema)
            val avisoCota = criarAvisoCota(tema)
            val raiz = criarLayout(tema, titulo, botao, botaoCota, avisoCota).apply {
                measure(
                    View.MeasureSpec.makeMeasureSpec(400, View.MeasureSpec.EXACTLY),
                    View.MeasureSpec.makeMeasureSpec(360, View.MeasureSpec.EXACTLY),
                )
                layout(0, 0, 400, 360)
            }
            val no = RenderNode("Foco").apply {
                setPosition(0, 0, 400, 360)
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
                    prepararRenderizador(no, 400, 360)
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
            textSize = 24f
            setTextColor(COR_TEXTO)
            typeface = Typeface.DEFAULT_BOLD
            gravity = Gravity.CENTER
        }

        private fun criarBotao(contexto: Context) = Button(contexto, null, 0).apply {
            text = VOLTAR
            isAllCaps = false
            textSize = 15f
            typeface = Typeface.DEFAULT_BOLD
            setTextColor(COR_TEXTO_DESTAQUE)
            background = GradientDrawable().apply {
                shape = GradientDrawable.RECTANGLE
                cornerRadius = dp(contexto, 999).toFloat()
                setColor(COR_DESTAQUE)
            }
            setPadding(dp(contexto, 28), dp(contexto, 12), dp(contexto, 28), dp(contexto, 12))
            minHeight = dp(contexto, 48)
        }

        private fun criarBotaoCota(contexto: Context) = Button(contexto, null, 0).apply {
            isAllCaps = false
            textSize = 14f
            typeface = Typeface.DEFAULT_BOLD
            setTextColor(COR_DESTAQUE)
            background = GradientDrawable().apply {
                shape = GradientDrawable.RECTANGLE
                cornerRadius = dp(contexto, 999).toFloat()
                setColor(COR_CARD2)
                setStroke(dp(contexto, 1), COR_DESTAQUE)
            }
            setPadding(dp(contexto, 24), dp(contexto, 10), dp(contexto, 24), dp(contexto, 10))
            minHeight = dp(contexto, 46)
            visibility = View.GONE
        }

        private fun criarAvisoCota(contexto: Context) = TextView(contexto, null, 0).apply {
            text = "Cota diária esgotada · volta amanhã"
            textSize = 13f
            setTextColor(COR_SECUNDARIO)
            gravity = Gravity.CENTER
            visibility = View.GONE
        }

        private fun criarLayout(
            contexto: Context,
            titulo: TextView,
            botao: Button,
            botaoCota: Button,
            avisoCota: TextView,
        ): LinearLayout {
            val raiz = LinearLayout(contexto).apply {
                orientation = LinearLayout.VERTICAL
                gravity = Gravity.CENTER
                setBackgroundColor(COR_FUNDO)
                setPadding(dp(contexto, 24), dp(contexto, 24), dp(contexto, 24), dp(contexto, 24))
            }

            val cartao = LinearLayout(contexto).apply {
                orientation = LinearLayout.VERTICAL
                gravity = Gravity.CENTER_HORIZONTAL
                background = GradientDrawable().apply {
                    shape = GradientDrawable.RECTANGLE
                    cornerRadius = dp(contexto, 24).toFloat()
                    setColor(COR_CARD)
                    setStroke(dp(contexto, 1), COR_BORDA)
                }
                setPadding(dp(contexto, 28), dp(contexto, 32), dp(contexto, 28), dp(contexto, 32))
            }

            val logo = ImageView(contexto).apply {
                setImageResource(R.drawable.ic_launcher_foreground)
                contentDescription = "Foco"
            }
            cartao.addView(
                logo,
                LinearLayout.LayoutParams(dp(contexto, 88), dp(contexto, 88)).apply {
                    bottomMargin = dp(contexto, 12)
                },
            )

            val selo = TextView(contexto, null, 0).apply {
                text = "SESSÃO DE FOCO ATIVA"
                textSize = 11f
                letterSpacing = 0.08f
                typeface = Typeface.DEFAULT_BOLD
                setTextColor(COR_DESTAQUE)
                background = GradientDrawable().apply {
                    shape = GradientDrawable.RECTANGLE
                    cornerRadius = dp(contexto, 999).toFloat()
                    setColor(COR_CARD2)
                    setStroke(dp(contexto, 1), COR_DESTAQUE)
                }
                setPadding(dp(contexto, 14), dp(contexto, 6), dp(contexto, 14), dp(contexto, 6))
            }
            cartao.addView(
                selo,
                LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WRAP_CONTENT,
                    ViewGroup.LayoutParams.WRAP_CONTENT,
                ).apply {
                    bottomMargin = dp(contexto, 20)
                },
            )

            val anel = LinearLayout(contexto).apply {
                gravity = Gravity.CENTER
                background = GradientDrawable().apply {
                    shape = GradientDrawable.RECTANGLE
                    cornerRadius = dp(contexto, 999).toFloat()
                    setColor(COR_FUNDO)
                    setStroke(dp(contexto, 2), COR_DESTAQUE)
                }
                setPadding(dp(contexto, 22), dp(contexto, 14), dp(contexto, 22), dp(contexto, 14))
                addView(titulo)
            }
            cartao.addView(
                anel,
                LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.WRAP_CONTENT,
                    ViewGroup.LayoutParams.WRAP_CONTENT,
                ).apply {
                    bottomMargin = dp(contexto, 24)
                },
            )

            cartao.addView(
                botao,
                LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MATCH_PARENT,
                    ViewGroup.LayoutParams.WRAP_CONTENT,
                ),
            )

            cartao.addView(
                botaoCota,
                LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MATCH_PARENT,
                    ViewGroup.LayoutParams.WRAP_CONTENT,
                ).apply {
                    topMargin = dp(contexto, 12)
                },
            )

            cartao.addView(
                avisoCota,
                LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MATCH_PARENT,
                    ViewGroup.LayoutParams.WRAP_CONTENT,
                ).apply {
                    topMargin = dp(contexto, 12)
                },
            )

            raiz.addView(
                cartao,
                LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MATCH_PARENT,
                    ViewGroup.LayoutParams.WRAP_CONTENT,
                ),
            )
            return raiz
        }
    }

    private val ui = Handler(Looper.getMainLooper())
    private lateinit var titulo: TextView
    private lateinit var botaoCota: Button
    private lateinit var avisoCota: TextView

    private val verificar = object : Runnable {
        override fun run() {
            val c = ControleGlobal.obter(this@BloqueioActivity)
            if (!c.bloqueioAtivo) { finish(); return }
            val novo = textoAte()
            if (titulo.text.toString() != novo) titulo.text = novo
            atualizarCota()
            ui.postDelayed(this, 1000)
        }
    }

    private fun textoAte(): String {
        val fim = ControleGlobal.obter(this).fimUtc ?: return "Bloqueado"
        return "Bloqueado até " + FORMATO_HORA.format(fim.atZone(ZoneId.systemDefault()))
    }

    private fun atualizarCota() {
        val pacote = intent?.getStringExtra(EXTRA_PACOTE)
        val dominio = intent?.getStringExtra(EXTRA_DOMINIO)
        if (pacote.isNullOrBlank() && dominio.isNullOrBlank()) {
            botaoCota.visibility = View.GONE
            avisoCota.visibility = View.GONE
            return
        }
        val controle = ControleGlobal.obter(this)
        val cota = controle.cotaDisponivelPara(pacote, dominio)
        if (cota == null) {
            botaoCota.visibility = View.GONE
            avisoCota.visibility = View.GONE
        } else if (cota.restanteSegundos > 0L) {
            val mm = cota.restanteSegundos / 60L
            val ss = cota.restanteSegundos % 60L
            botaoCota.text = String.format(Locale.ROOT, "Usar cota (%02d:%02d restantes)", mm, ss)
            botaoCota.visibility = View.VISIBLE
            avisoCota.visibility = View.GONE
            botaoCota.setOnClickListener {
                val erro = controle.ativarCota(cota.tipo, cota.alvo)
                if (erro == null) finish() else atualizarCota()
            }
        } else {
            botaoCota.visibility = View.GONE
            avisoCota.visibility = View.VISIBLE
        }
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
        botaoCota = criarBotaoCota(this)
        avisoCota = criarAvisoCota(this)
        setContentView(criarLayout(this, titulo, voltar, botaoCota, avisoCota))
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        atualizarCota()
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
        atualizarCota()
        ui.postDelayed(verificar, 1000)
    }

    override fun onPause() {
        ui.removeCallbacks(verificar)
        super.onPause()
    }

    @Deprecated("Voltar leva ao início, não ao app bloqueado")
    override fun onBackPressed() = irParaInicio()

    private fun irParaInicio() {
        startActivity(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
        finish()
    }
}

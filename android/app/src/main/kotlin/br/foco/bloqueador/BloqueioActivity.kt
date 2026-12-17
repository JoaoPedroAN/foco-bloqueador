package br.foco.bloqueador

import android.app.Activity
import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.view.Gravity
import android.widget.Button
import android.widget.LinearLayout
import android.widget.TextView
import java.time.ZoneId
import java.time.format.DateTimeFormatter

/** Tela "Bloqueado até HH:MM" que cobre o app bloqueado (A03). Fecha sozinha quando a sessão acaba. */
class BloqueioActivity : Activity() {
    companion object {
        private val FORMATO_HORA = DateTimeFormatter.ofPattern("HH:mm")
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
        if (BuildConfig.EH_DEV) android.util.Log.i("A03Prova", "bloqueioCreateNs=${android.os.SystemClock.elapsedRealtimeNanos()}")
        super.onCreate(savedInstanceState)
        if (android.os.Build.VERSION.SDK_INT >= 33) {
            onBackInvokedDispatcher.registerOnBackInvokedCallback(
                android.window.OnBackInvokedDispatcher.PRIORITY_DEFAULT,
            ) { irParaInicio() }
        }
        titulo = TextView(this).apply { textSize = 26f; setTextColor(Color.WHITE); gravity = Gravity.CENTER; text = textoAte() }
        val subtitulo = TextView(this).apply {
            textSize = 16f; setTextColor(Color.LTGRAY); gravity = Gravity.CENTER
            text = "Este app está na sua lista de foco. Volte aos estudos."
            setPadding(48, 24, 48, 48)
        }
        val voltar = Button(this).apply {
            background = null
            setTextColor(Color.WHITE)
            text = "Voltar ao início"
            setPadding(48, 24, 48, 24)
            setOnClickListener { irParaInicio() }
        }
        setContentView(LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; gravity = Gravity.CENTER
            addView(titulo); addView(subtitulo); addView(voltar)
        })
    }

    override fun onResume() {
        if (BuildConfig.EH_DEV) android.util.Log.i("A03Prova", "bloqueioResumeNs=${android.os.SystemClock.elapsedRealtimeNanos()}")
        super.onResume()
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

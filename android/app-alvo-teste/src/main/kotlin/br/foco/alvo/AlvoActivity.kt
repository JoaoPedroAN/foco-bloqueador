package br.foco.alvo

import android.app.Activity
import android.graphics.Color
import android.os.Bundle
import android.view.Gravity
import android.widget.TextView

/** Tela única do app-alvo: se aparecer, o bloqueio falhou. */
class AlvoActivity : Activity() {
    override fun onResume() {
        val abertura = android.os.SystemClock.elapsedRealtimeNanos()
        super.onResume()
        android.util.Log.i("A03Alvo", "aberturaNs=$abertura")
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(TextView(this).apply {
            text = "APP ALVO DE TESTE (aberto)"; textSize = 28f; gravity = Gravity.CENTER
            setBackgroundColor(Color.parseColor("#FFF3B0"))
        })
    }
}

package br.foco.bloqueador

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.util.Log
import br.foco.bloqueador.nucleo.RestauracaoAndroid

class FocoBootReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val app = context.applicationContext
        if (!RestauracaoAndroid.deveRestaurar(intent.action, ControleGlobal.obter(app).bloqueioAtivo)) return
        runCatching { FocoVpnService.iniciar(app, 0) }
            .onSuccess { Log.i("FocoBoot", "sessão ativa restaurada no boot") }
            .onFailure { Log.w("FocoBoot", "não foi possível iniciar o serviço após o boot", it) }
    }
}

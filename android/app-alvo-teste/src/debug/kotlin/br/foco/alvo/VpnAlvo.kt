package br.foco.alvo

import android.app.Activity
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.Intent
import android.net.VpnService
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.ParcelFileDescriptor

/** Segunda VPN descartável para o teste do diálogo oficial, somente no alvo debug do AVD. */
class ConsentimentoAlvo : Activity() {
    @Suppress("DEPRECATION")
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if (Build.HARDWARE !in setOf("ranchu", "goldfish")) return finish()
        if (savedInstanceState == null) {
            val pedido = VpnService.prepare(this) ?: return finish()
            startActivityForResult(pedido, 1)
        }
    }

    @Deprecated("Diálogo de teste do Android")
    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        super.onActivityResult(requestCode, resultCode, data)
        if (requestCode == 1 && resultCode == RESULT_OK) {
            startForegroundService(Intent(this, VpnAlvo::class.java))
        }
        finish()
    }
}

class VpnAlvo : VpnService() {
    private var interfaceTeste: ParcelFileDescriptor? = null
    private val limite = Handler(Looper.getMainLooper())

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        val canal = NotificationChannel("alvo", "Teste de troca de VPN", NotificationManager.IMPORTANCE_LOW)
        getSystemService(NotificationManager::class.java).createNotificationChannel(canal)
        startForeground(1, Notification.Builder(this, canal.id).setSmallIcon(android.R.drawable.ic_dialog_info)
            .setContentTitle("VPN de teste sem rotas").build())
        // Sem rota, DNS ou leitura de pacotes; apenas o próprio alvo participa.
        if (prepare(this) == null && interfaceTeste == null) {
            interfaceTeste = Builder().setSession("VPN de teste").addAllowedApplication(packageName)
                .addAddress("192.0.2.2", 32).establish()
        }
        if (interfaceTeste == null) stopSelf()
        limite.postDelayed({ stopSelf() }, 120_000L)
        return START_NOT_STICKY
    }

    override fun onDestroy() {
        limite.removeCallbacksAndMessages(null)
        interfaceTeste?.close()
        super.onDestroy()
    }
}

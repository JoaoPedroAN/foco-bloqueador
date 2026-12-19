package br.foco.bloqueador

import android.app.AlarmManager
import android.app.PendingIntent
import android.content.*
import android.os.Build
import android.os.SystemClock
import android.util.Log
import androidx.work.*
import java.time.Duration
import java.time.ZoneId
import java.util.concurrent.TimeUnit

object AgendaAndroid {
    private const val NOME = "agenda-foco"

    fun permitido(ctx: Context) = Build.VERSION.SDK_INT < 31 ||
        ctx.getSystemService(AlarmManager::class.java).canScheduleExactAlarms()

    fun verificar(context: Context) {
        avaliar(context, 0)
    }

    @Synchronized internal fun avaliar(context: Context, tentativa: Int): ResultadoAgenda {
        if (!BuildConfig.EH_DEV) return ResultadoAgenda.OCIOSA
        val ctx = context.applicationContext
        val controle = ControleGlobal.obter(ctx)
        val agenda = controle.agendaDisponivel() ?: return falhaAgenda(tentativa)
        val alarme = ctx.getSystemService(AlarmManager::class.java)
        val evento = PendingIntent.getBroadcast(ctx, 8, Intent(ctx, AlarmeAgenda::class.java),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        val trabalho = WorkManager.getInstance(ctx)
        if (agenda.regras.none { it.ligado } && agenda.aplica == null) {
            alarme.cancel(evento)
            trabalho.cancelUniqueWork(NOME)
            return ResultadoAgenda.OCIOSA
        }
        trabalho.enqueueUniquePeriodicWork(NOME, ExistingPeriodicWorkPolicy.KEEP,
            PeriodicWorkRequestBuilder<VerificacaoAgenda>(15, TimeUnit.MINUTES).build())
        val agora = controle.horaParaConfirmar()
        val (ativa, transicao) = agenda.consultar(agora, ZoneId.systemDefault())
        val proxima = listOfNotNull(transicao, agenda.aplica).minOrNull()
        if (proxima != null) {
            val quando = SystemClock.elapsedRealtime() + Duration.between(agora, proxima).toMillis().coerceAtLeast(1)
            try {
                if (permitido(ctx)) {
                    alarme.setExactAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, quando, evento)
                    Log.i("FocoAgenda", "exato programado=$proxima")
                }
                else alarme.setAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, quando, evento)
            } catch (_: SecurityException) {
                alarme.setAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, quando, evento)
            }
        }
        return solicitarJanela(ativa, tentativa, {
            val motivo = it.javaClass.simpleName
            ctx.getSharedPreferences(NOME, Context.MODE_PRIVATE).edit()
                .putString("ultimaFalha", "${System.currentTimeMillis()} $tentativa $motivo").apply()
            Log.w("FocoAgenda", "Falha ao solicitar VPN da janela: $motivo")
        }) {
            FocoVpnService.iniciar(ctx, 0)
        }
    }
}

class AlarmeAgenda : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        Log.i("FocoAgenda", "recebido=${java.time.Instant.now()} evento=${intent.action ?: "alarme"}")
        AgendaAndroid.verificar(context)
    }
}

class VerificacaoAgenda(ctx: Context, params: WorkerParameters) : Worker(ctx, params) {
    override fun doWork(): Result {
        ControleGlobal.atualizarHora(applicationContext)
        val resultado = AgendaAndroid.avaliar(applicationContext, runAttemptCount)
        Log.i("FocoAgenda", "Worker tentativa=$runAttemptCount resultado=$resultado")
        return when (resultado) {
            ResultadoAgenda.REPETIR -> Result.retry()
            ResultadoAgenda.FALHA -> Result.failure()
            else -> Result.success()
        }
    }
}

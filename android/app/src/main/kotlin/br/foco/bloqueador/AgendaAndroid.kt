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

    @Synchronized fun verificar(context: Context) {
        if (!BuildConfig.EH_DEV) return
        val ctx = context.applicationContext
        val controle = ControleGlobal.obter(ctx)
        val agenda = controle.agenda()
        val alarme = ctx.getSystemService(AlarmManager::class.java)
        val evento = PendingIntent.getBroadcast(ctx, 8, Intent(ctx, AlarmeAgenda::class.java),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        val trabalho = WorkManager.getInstance(ctx)
        if (agenda.regras.none { it.ligado } && agenda.aplica == null) {
            alarme.cancel(evento)
            trabalho.cancelUniqueWork(NOME)
            return
        }
        trabalho.enqueueUniquePeriodicWork(NOME, ExistingPeriodicWorkPolicy.KEEP,
            PeriodicWorkRequestBuilder<VerificacaoAgenda>(15, TimeUnit.MINUTES).build())
        val agora = controle.horaParaConfirmar()
        val (ativa, transicao) = agenda.consultar(agora, ZoneId.systemDefault())
        val proxima = listOfNotNull(transicao, agenda.aplica).minOrNull()
        if (proxima != null) {
            val quando = SystemClock.elapsedRealtime() + Duration.between(agora, proxima).toMillis().coerceAtLeast(1)
            try {
                if (permitido(ctx)) alarme.setExactAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, quando, evento)
                else alarme.setAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, quando, evento)
            } catch (_: SecurityException) {
                alarme.setAndAllowWhileIdle(AlarmManager.ELAPSED_REALTIME_WAKEUP, quando, evento)
            }
        }
        solicitarJanela(ativa, 0, { Log.w("FocoAgenda", "Falha ao restaurar VPN da janela", it) }) {
            FocoVpnService.iniciar(ctx, 0)
        }
    }
}

class AlarmeAgenda : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) = AgendaAndroid.verificar(context)
}

class VerificacaoAgenda(ctx: Context, params: WorkerParameters) : Worker(ctx, params) {
    override fun doWork(): Result {
        ControleGlobal.atualizarHora(applicationContext)
        AgendaAndroid.verificar(applicationContext)
        return Result.success()
    }
}

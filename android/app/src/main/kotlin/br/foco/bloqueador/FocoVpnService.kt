package br.foco.bloqueador

import android.app.KeyguardManager
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.net.VpnService
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.os.ResultReceiver
import android.os.ParcelFileDescriptor
import android.os.SystemClock
import android.provider.Settings
import android.util.Log
import androidx.core.app.NotificationCompat
import br.foco.bloqueador.nucleo.ControleSessao
import br.foco.bloqueador.nucleo.Decisao
import br.foco.bloqueador.nucleo.EstadoReconexaoVpn
import br.foco.bloqueador.nucleo.ResolvedorDns
import java.io.FileInputStream
import java.io.FileOutputStream
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.time.Duration
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.concurrent.ExecutorService
import java.util.concurrent.Executors

/**
 * VPN local de DNS (PLANO A02). Só o IP do DNS virtual entra na interface virtual; as consultas de domínios da lista
 * recebem "não existe" e as demais são repassadas ao Cloudflare for Families (1.1.1.3). O resto do tráfego não passa por aqui.
 * Enquanto houver sessão (ou o teto de 12 h de um sessao.json ilegível) a notificação "Sessão até HH:MM" fica fixa;
 * quando acaba, a VPN desliga sozinha. Não existe comando de parar.
 */
class FocoVpnService : VpnService() {

    companion object {
        private const val TAG = "FocoVpn"
        const val ACAO_INICIAR = "br.foco.bloqueador.INICIAR"
        const val EXTRA_MINUTOS = "minutos"
        private const val EXTRA_RESPOSTA_INICIO = "resposta_inicio"
        internal const val MOTIVO_INICIO = "motivo_inicio"
        private const val EXTRA_MINUTO_CONFIRMADO = "minuto_confirmado"
        private const val CANAL = "foco_sessao"
        private const val ID_NOTIFICACAO = 1
        private val DNS_VIRTUAL = byteArrayOf(10, 77, 0, 1)
        private const val ENDERECO_APP = "10.77.0.2"
        private val UPSTREAMS = listOf("1.1.1.3", "1.0.0.3")

        internal fun usaDnsParticularEstrito(contexto: Context): Boolean =
            Settings.Global.getString(contexto.contentResolver, "private_dns_mode") == "hostname"

        /** Inicia uma sessão de [minutos] (ou só restaura a que estiver gravada, se [minutos] for 0). */
        fun iniciar(
            contexto: Context,
            minutos: Int,
            minutoConfirmado: Long? = null,
            resposta: ResultReceiver? = null,
        ) {
            val i = Intent(contexto, FocoVpnService::class.java).setAction(ACAO_INICIAR).putExtra(EXTRA_MINUTOS, minutos)
            minutoConfirmado?.let { i.putExtra(EXTRA_MINUTO_CONFIRMADO, it) }
            resposta?.let { i.putExtra(EXTRA_RESPOSTA_INICIO, it) }
            contexto.startForegroundService(i)
        }
    }

    @Volatile private var rodando = false
    @Volatile private var controle: ControleSessao? = null
    private var principal: ExecutorService? = null
    private var tunel: Tunel? = null
    private val estadoVpn = EstadoReconexaoVpn()
    private val resolvedor = ResolvedorDns(DNS_VIRTUAL)

    @Suppress("DEPRECATION")
    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        val resposta = intent?.getParcelableExtra<ResultReceiver>(EXTRA_RESPOSTA_INICIO)
        if (rodando) {
            val minutos = intent?.getIntExtra(EXTRA_MINUTOS, 0) ?: 0
            if (minutos > 0 && ControleGlobal.obter(this).janelaAtiva &&
                !ControleGlobal.obter(this).manualAtiva && !usaDnsParticularEstrito(this)
            ) {
                val confirmado = intent?.getLongExtra(EXTRA_MINUTO_CONFIRMADO, Long.MIN_VALUE)
                    ?.takeUnless { it == Long.MIN_VALUE }
                val r = ControleGlobal.obter(this).iniciar(Duration.ofMinutes(minutos.toLong()), confirmado)
                responderInicio(resposta, r.motivo)
            } else if (minutos > 0) {
                Log.i(TAG, "iniciar($minutos min): aceita=false motivo=ja_ativa")
                responderInicio(resposta, "ja_ativa")
            }
            if (minutos == 0) estadoVpn.aoSolicitarReconexao()
            return START_STICKY
        }
        val minutos = intent?.getIntExtra(EXTRA_MINUTOS, 0) ?: 0
        if (minutos <= 0 && !ControleGlobal.obter(this).bloqueioAtivo) {
            // Ex.: disparo do sistema ("VPN sempre ativa") fora da sessão: não mantém túnel nem serviço aberto (R4).
            garantirCanal()
            iniciarPrimeiroPlano("Foco: fora da sessão")
            encerrar()
            return START_NOT_STICKY
        }
        garantirCanal()
        iniciarPrimeiroPlano("Foco: preparando a sessão…")
        rodando = true
        principal = Executors.newSingleThreadExecutor { r -> Thread(r, "foco-sessao") }
        val minutoConfirmado = intent?.getLongExtra(EXTRA_MINUTO_CONFIRMADO, Long.MIN_VALUE)
            ?.takeUnless { it == Long.MIN_VALUE }
        principal!!.execute { executar(minutos, minutoConfirmado, resposta) }
        return START_STICKY // se o sistema matar o serviço, ele volta e restaura a sessão do arquivo
    }

    private fun executar(minutos: Int, minutoConfirmado: Long?, resposta: ResultReceiver?) {
        try {
            val c = ControleGlobal.obter(this)
            controle = c
            if (minutos > 0 && c.manualAtiva) responderInicio(resposta, "ja_ativa")
            if (minutos > 0 && !c.manualAtiva) {
                if (usaDnsParticularEstrito(this)) {
                    Log.i(TAG, "iniciar($minutos min): aceita=false motivo=dns_particular_estrito")
                    responderInicio(resposta, "dns_particular_estrito")
                    return
                }
                val r = c.iniciar(Duration.ofMinutes(minutos.toLong()), minutoConfirmado)
                Log.i(TAG, "iniciar($minutos min): aceita=${r.aceita} motivo=${r.motivo}")
                responderInicio(resposta, r.motivo)
            }
            var ultimaNotificacao = ""
            val pm = getSystemService(PowerManager::class.java)
            val km = getSystemService(KeyguardManager::class.java)
            while (rodando && c.bloqueioAtivo) {
                val telaInterativa = (pm?.isInteractive != false) && (km?.isKeyguardLocked != true)
                c.tick(telaInterativa)
                // Só o executor da sessão troca o túnel. Um leitor antigo só marca a própria instância.
                if (tunel?.leitorTerminou == true) {
                    Log.w(TAG, "leitor DNS interrompido, liberando interface")
                    fecharTunel()
                }
                val passo = estadoVpn.avaliar(
                    c.bloqueioAtivo,
                    SystemClock.elapsedRealtime(),
                    prepare(this) == null,
                    dnsEstrito = usaDnsParticularEstrito(this),
                )
                if (passo.encerrar) break
                if (passo.fecharTunel) fecharTunel()
                if (passo.gravarSessao) c.gravarAgora()
                if (passo.tentarReligar) {
                    runCatching { abrirVpn() }.onFailure { Log.w(TAG, "falha ao tentar religar a VPN", it) }
                }
                val hora = c.fimUtc?.atZone(ZoneId.systemDefault())?.let { DateTimeFormatter.ofPattern("HH:mm").format(it) }
                val texto = estadoVpn.textoNotificacao(hora, c.resumoNotificacaoCotaAtiva())
                if (texto != ultimaNotificacao) {
                    ultimaNotificacao = texto
                    iniciarPrimeiroPlano(texto)
                }
                Thread.sleep(1000)
            }
            Log.i(TAG, "sessão terminou: desligando a VPN")
        } catch (e: InterruptedException) {
            // serviço sendo destruído
        } catch (e: Exception) {
            Log.e(TAG, "falha no serviço", e)
        } finally {
            encerrar()
        }
    }

    private fun responderInicio(resposta: ResultReceiver?, motivo: String?) {
        resposta?.send(if (motivo == null) 0 else 1, Bundle().apply { putString(MOTIVO_INICIO, motivo) })
    }

    private fun abrirVpn() {
        val b = Builder()
            .setSession("Foco")
            .addAddress(ENDERECO_APP, 32)
            .addDnsServer(DNS_VIRTUAL.joinToString("."))
            .addRoute(DNS_VIRTUAL.joinToString("."), 32) // só o DNS virtual passa por aqui
            .setMtu(1500)
            .setBlocking(true)
        fun permitido() = rodando && controle?.bloqueioAtivo == true &&
            prepare(this) == null && !usaDnsParticularEstrito(this)
        if (!permitido()) return
        val descritor = b.establish() ?: return
        try {
            if (!permitido()) return descritor.close()
            val novo = Tunel(descritor)
            tunel = novo
            lacoDeConsultas(novo)
            estadoVpn.aoAbrirTunel()
            Log.i(TAG, "túnel DNS ativo")
        } catch (e: Exception) {
            if (tunel == null) descritor.close() else fecharTunel()
            throw e
        }
    }

    private class Tunel(val descritor: ParcelFileDescriptor) {
        private val saida = FileOutputStream(descritor.fileDescriptor)
        val pool: ExecutorService = Executors.newFixedThreadPool(8) { r ->
            Thread(r, "foco-dns").apply { isDaemon = true }
        }
        @Volatile var leitorTerminou = false
        @Volatile var aberto = true
            private set

        @Synchronized fun escrever(pacote: ByteArray) {
            if (aberto) saida.write(pacote)
        }

        @Synchronized fun fechar() {
            if (!aberto) return
            aberto = false
            runCatching { descritor.close() }
            pool.shutdownNow()
        }
    }

    private fun lacoDeConsultas(tun: Tunel) {
        val entrada = FileInputStream(tun.descritor.fileDescriptor)
        Thread({
            val buf = ByteArray(32767)
            lerConsultas({ rodando && tun.aberto }, { LeituraTunel.ler(entrada, buf) }, { n ->
                    val pacote = buf.copyOf(n)
                    val ctrl = controle!!
                    val lista = ctrl.lista()
                    val excecoes = ctrl.excecoesCotaAtivas()
                    val porno = ctrl.dominiosPornoExternosAtuais()
                    when (val d = resolvedor.decidir(pacote, n, lista, excecoes, porno)) {
                        is Decisao.Responder -> escrever(tun, d.pacote)
                        is Decisao.Encaminhar -> tun.pool.execute {
                            val resp = repassar(d.consulta.dados)
                            if (resp != null) escrever(tun, resolvedor.embrulharResposta(d.consulta, resp))
                        }
                        Decisao.Ignorar -> {}
                    }
            }, { Log.w(TAG, "laço de consultas terminou: ${it.message}") }, { tun.leitorTerminou = true })
        }, "foco-tun").apply { isDaemon = true }.start()
    }

    private fun escrever(tun: Tunel, pacote: ByteArray) {
        runCatching { tun.escrever(pacote) }
            .onFailure { Log.w(TAG, "falha ao escrever na VPN", it) }
    }

    private fun fecharTunel() {
        tunel?.fechar()
        tunel = null
        estadoVpn.aoFecharTunel()
    }

    /** Repasse ao DNS de verdade, por um socket que NÃO passa pela VPN (protect). */
    private fun repassar(consulta: ByteArray): ByteArray? {
        for (servidor in UPSTREAMS) {
            try {
                DatagramSocket().use { s ->
                    protect(s)
                    s.soTimeout = 3000
                    s.send(DatagramPacket(consulta, consulta.size, InetAddress.getByName(servidor), 53))
                    val buf = ByteArray(4096)
                    val p = DatagramPacket(buf, buf.size)
                    s.receive(p)
                    return buf.copyOf(p.length)
                }
            } catch (e: Exception) {
                Log.w(TAG, "DNS $servidor falhou: ${e.message}")
            }
        }
        return null
    }

    private fun encerrar() {
        rodando = false
        runCatching {
            val c = controle
            if (c != null) {
                if (!c.bloqueioAtivo) c.pausarTodasCotas()
                c.gravarAgora()
            }
        }
        fecharTunel()
        stopForeground(STOP_FOREGROUND_REMOVE)
        stopSelf()
    }

    override fun onTaskRemoved(rootIntent: Intent?) {
        runCatching { controle?.gravarAgora() }
        super.onTaskRemoved(rootIntent)
    }

    override fun onDestroy() {
        runCatching { controle?.gravarAgora() }
        rodando = false
        principal?.shutdownNow()
        super.onDestroy()
    }

    override fun onRevoke() {
        // O framework pode chamar em outra thread. O executor encerra a interface antiga e tenta religar.
        Log.w(TAG, "VPN revogada pelo sistema/usuário")
        estadoVpn.aoRevogar()
    }

    private fun garantirCanal() {
        val nm = getSystemService(NotificationManager::class.java)
        if (nm.getNotificationChannel(CANAL) == null)
            nm.createNotificationChannel(NotificationChannel(CANAL, "Sessão de foco", NotificationManager.IMPORTANCE_LOW))
    }

    private fun notificacao(texto: String): Notification =
        NotificationCompat.Builder(this, CANAL)
            .setSmallIcon(android.R.drawable.ic_lock_idle_lock)
            .setContentTitle("Foco")
            .setContentText(texto)
            .setContentIntent(PendingIntent.getActivity(
                this, 0, Intent(this, OrientacaoVpnActivity::class.java), PendingIntent.FLAG_IMMUTABLE,
            ))
            .setForegroundServiceBehavior(NotificationCompat.FOREGROUND_SERVICE_IMMEDIATE)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setPriority(NotificationCompat.PRIORITY_LOW)
            .build()

    private fun iniciarPrimeiroPlano(texto: String) {
        if (Build.VERSION.SDK_INT >= 34) {
            startForeground(ID_NOTIFICACAO, notificacao(texto), ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE)
        } else {
            startForeground(ID_NOTIFICACAO, notificacao(texto))
        }
    }
}

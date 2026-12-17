package br.foco.bloqueador

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.net.VpnService
import android.os.ParcelFileDescriptor
import android.util.Log
import androidx.core.app.NotificationCompat
import br.foco.bloqueador.nucleo.ControleSessao
import br.foco.bloqueador.nucleo.Decisao
import br.foco.bloqueador.nucleo.Limites
import br.foco.bloqueador.nucleo.ListaPadrao
import br.foco.bloqueador.nucleo.RelogioMonotonicoAndroid
import br.foco.bloqueador.nucleo.RelogioRedeHttp
import br.foco.bloqueador.nucleo.RelogioSistemaReal
import br.foco.bloqueador.nucleo.Relogios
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
        private const val CANAL = "foco_sessao"
        private const val ID_NOTIFICACAO = 1
        private val DNS_VIRTUAL = byteArrayOf(10, 77, 0, 1)
        private val ENDERECO_APP = "10.77.0.2"
        private val UPSTREAMS = listOf("1.1.1.3", "1.0.0.3")

        /** Inicia uma sessão de [minutos] (ou só restaura a que estiver gravada, se [minutos] for 0). */
        fun iniciar(contexto: Context, minutos: Int) {
            val i = Intent(contexto, FocoVpnService::class.java).setAction(ACAO_INICIAR).putExtra(EXTRA_MINUTOS, minutos)
            contexto.startForegroundService(i)
        }
    }

    @Volatile private var rodando = false
    private var controle: ControleSessao? = null
    private var tun: ParcelFileDescriptor? = null
    private var saida: FileOutputStream? = null
    private var principal: ExecutorService? = null
    private var pool: ExecutorService? = null
    private val resolvedor = ResolvedorDns(DNS_VIRTUAL)

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        garantirCanal()
        iniciarPrimeiroPlano("Foco: preparando a sessão…")
        if (rodando) {
            // Pedido novo com o serviço já rodando (ex.: segunda tentativa de iniciar): a regra "já existe sessão ativa" decide.
            val minutos = intent?.getIntExtra(EXTRA_MINUTOS, 0) ?: 0
            if (minutos > 0) principal?.execute { controle?.iniciar(Duration.ofMinutes(minutos.toLong())) }
            return START_STICKY
        }
        rodando = true
        val minutos = intent?.getIntExtra(EXTRA_MINUTOS, 0) ?: 0
        principal = Executors.newSingleThreadExecutor { r -> Thread(r, "foco-sessao") }
        principal!!.execute { executar(minutos) }
        return START_STICKY // se o sistema matar o serviço, ele volta e restaura a sessão do arquivo
    }

    private fun executar(minutos: Int) {
        try {
            val relogioRede = RelogioRedeHttp.padrao(RelogioMonotonicoAndroid())
            val relogios = Relogios(RelogioMonotonicoAndroid(), RelogioSistemaReal(), relogioRede)
            val c = ControleSessao(
                filesDir, relogios, Limites.atual, { ListaPadrao.atual }, { Log.i(TAG, it) },
                atualizarRede = { Thread({ relogioRede.atualizar() }, "foco-hora").start() },
            )
            controle = c
            Thread({ relogioRede.atualizar() }, "foco-hora-inicial").start() // não atrasa o início
            c.carregar()
            if (minutos > 0) {
                val r = c.iniciar(Duration.ofMinutes(minutos.toLong()))
                Log.i(TAG, "iniciar($minutos min): aceita=${r.aceita} motivo=${r.motivo}")
            }
            if (!c.bloqueioAtivo) return
            abrirVpn()
            lacoDeConsultas()
            var ultimaNotificacao = ""
            while (rodando && c.bloqueioAtivo) {
                c.tick()
                val texto = "Sessão até " + DateTimeFormatter.ofPattern("HH:mm").format(c.fimUtc!!.atZone(ZoneId.systemDefault()))
                if (texto != ultimaNotificacao) { ultimaNotificacao = texto; atualizarNotificacao(texto) }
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

    private fun abrirVpn() {
        val b = Builder()
            .setSession("Foco")
            .addAddress(ENDERECO_APP, 32)
            .addDnsServer(DNS_VIRTUAL.joinToString("."))
            .addRoute(DNS_VIRTUAL.joinToString("."), 32) // só o DNS virtual passa por aqui
            .setMtu(1500)
            .setBlocking(true)
        tun = b.establish() ?: error("O consentimento de VPN não foi dado (VpnService.prepare).")
        saida = FileOutputStream(tun!!.fileDescriptor)
        pool = Executors.newFixedThreadPool(8) { r -> Thread(r, "foco-dns").apply { isDaemon = true } }
    }

    private fun lacoDeConsultas() {
        val entrada = FileInputStream(tun!!.fileDescriptor)
        Thread({
            val buf = ByteArray(32767)
            try {
                while (rodando) {
                    val n = entrada.read(buf)
                    if (n <= 0) continue
                    val pacote = buf.copyOf(n)
                    val lista = controle!!.lista()
                    when (val d = resolvedor.decidir(pacote, n, lista)) {
                        is Decisao.Responder -> escrever(d.pacote)
                        is Decisao.Encaminhar -> pool?.execute {
                            val resp = repassar(d.consulta.dados)
                            if (resp != null) escrever(resolvedor.embrulharResposta(d.consulta, resp))
                        }
                        Decisao.Ignorar -> {}
                    }
                }
            } catch (e: Exception) {
                if (rodando) Log.w(TAG, "laço de consultas terminou: ${e.message}")
            }
        }, "foco-tun").apply { isDaemon = true }.start()
    }

    @Synchronized private fun escrever(pacote: ByteArray) {
        try { saida?.write(pacote) } catch (e: Exception) { Log.w(TAG, "falha ao escrever na VPN: ${e.message}") }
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
        runCatching { controle?.gravarAgora() }
        runCatching { tun?.close() }
        tun = null
        pool?.shutdownNow()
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
        runCatching { tun?.close() }
        principal?.shutdownNow()
        super.onDestroy()
    }

    /** Se o usuário revogar a VPN pelas Configurações. (O bloqueio dessa tela é do A05.) */
    override fun onRevoke() {
        Log.w(TAG, "VPN revogada pelo sistema/usuário")
        runCatching { controle?.gravarAgora() }
        super.onRevoke()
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
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setPriority(NotificationCompat.PRIORITY_LOW)
            .build()

    private fun iniciarPrimeiroPlano(texto: String) {
        startForeground(ID_NOTIFICACAO, notificacao(texto), ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE)
    }

    private fun atualizarNotificacao(texto: String) {
        getSystemService(NotificationManager::class.java).notify(ID_NOTIFICACAO, notificacao(texto))
    }
}

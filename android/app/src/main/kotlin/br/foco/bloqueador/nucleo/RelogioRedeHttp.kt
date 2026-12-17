package br.foco.bloqueador.nucleo

import java.net.HttpURLConnection
import java.net.URL
import java.time.Duration
import java.time.Instant
import java.util.concurrent.Callable
import java.util.concurrent.Executors
import java.util.concurrent.TimeUnit

/**
 * Hora da internet: mediana do cabeçalho "Date" de 3 sites; só vale com pelo menos 2 respostas que concordem
 * (diferença de até 5 min). [obterHoraUtc] só lê o cache (nunca bloqueia): a hora do cache anda junto com o
 * contador monotônico. Porte de `RelogioRedeHttp.cs`.
 */
class RelogioRedeHttp(
    private val fontes: List<() -> Instant?>,
    private val monotonico: RelogioMonotonico,
    private val esperaMaxima: Duration = Duration.ofSeconds(8),
) : RelogioRede {
    private var hora: Instant? = null
    private var ancora: Duration = Duration.ZERO
    private val trava = Any()

    companion object {
        private val tolerancia = Duration.ofMinutes(5)
        private val validadeDoCache = Duration.ofHours(1)

        /** Os três sites padrão (HEAD, só lê o cabeçalho Date). */
        fun padrao(monotonico: RelogioMonotonico): RelogioRedeHttp {
            fun fonte(url: String): () -> Instant? = {
                val c = URL(url).openConnection() as HttpURLConnection
                try {
                    c.requestMethod = "HEAD"; c.connectTimeout = 4000; c.readTimeout = 4000; c.instanceFollowRedirects = false
                    val ms = c.getHeaderFieldDate("Date", -1L)
                    if (ms < 0) null else Instant.ofEpochMilli(ms)
                } finally { c.disconnect() }
            }
            return RelogioRedeHttp(listOf(fonte("https://www.microsoft.com"), fonte("https://www.cloudflare.com"), fonte("https://www.google.com")), monotonico)
        }
    }

    /** Consulta as fontes (em paralelo) e guarda a hora se houver consenso. Pode demorar alguns segundos. */
    fun atualizar() {
        val pool = Executors.newCachedThreadPool { r -> Thread(r, "foco-hora-rede").apply { isDaemon = true } }
        try {
            val futuros = fontes.map { f -> pool.submit(Callable { try { f() } catch (_: Exception) { null } }) }
            val limite = System.nanoTime() + esperaMaxima.toNanos()
            val horas = futuros.mapNotNull { fu ->
                try { fu.get(maxOf(1L, limite - System.nanoTime()), TimeUnit.NANOSECONDS) } catch (_: Exception) { null }
            }.sorted()
            if (horas.size < 2 || Duration.between(horas.first(), horas.last()) > tolerancia) return
            val mediana = horas[horas.size / 2]
            synchronized(trava) { hora = mediana; ancora = monotonico.agora }
        } finally { pool.shutdownNow() }
    }

    override fun obterHoraUtc(): Instant? = synchronized(trava) {
        val h = hora ?: return null
        val idade = monotonico.agora - ancora
        if (idade > validadeDoCache) null else h + idade
    }
}

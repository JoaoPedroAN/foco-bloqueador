package br.foco.bloqueador.nucleo

import android.os.SystemClock
import java.time.Duration
import java.time.Instant

/** Contador que só anda para frente e não obedece ao relógio do sistema (PLANO 3.4). */
interface RelogioMonotonico {
    /** Tempo decorrido desde uma origem arbitrária (zera quando o aparelho reinicia). */
    val agora: Duration
}

/** Relógio do sistema (o usuário pode mudá-lo). */
interface RelogioSistema {
    val agoraUtc: Instant
}

/** Hora vinda da internet. Devolve null quando não há rede. */
interface RelogioRede {
    fun obterHoraUtc(): Instant?
}

/** Os três relógios que o motor usa. */
data class Relogios(val monotonico: RelogioMonotonico, val sistema: RelogioSistema, val rede: RelogioRede)

/** `SystemClock.elapsedRealtime`: conta também com a tela apagada e não muda se o usuário mexer na hora. */
class RelogioMonotonicoAndroid : RelogioMonotonico {
    override val agora: Duration get() = Duration.ofMillis(SystemClock.elapsedRealtime())
}

class RelogioSistemaReal : RelogioSistema {
    override val agoraUtc: Instant get() = Instant.now()
}

/** Sem internet (a hora de rede de verdade entra no serviço do Android, A02/A05). */
class RelogioRedeIndisponivel : RelogioRede {
    override fun obterHoraUtc(): Instant? = null
}

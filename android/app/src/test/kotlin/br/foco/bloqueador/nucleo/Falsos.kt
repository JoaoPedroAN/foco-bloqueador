package br.foco.bloqueador.nucleo

import java.time.Duration
import java.time.Instant

/** Relógio monotônico controlado pelo teste. */
class MonotonicoFalso(inicial: Duration) : RelogioMonotonico {
    override var agora: Duration = inicial
        private set

    fun avancar(quanto: Duration) {
        agora += quanto
    }
}

/** Relógio do sistema controlado pelo teste (pode ir para frente e para trás). */
class SistemaFalso(override var agoraUtc: Instant = Instant.EPOCH) : RelogioSistema

/** Hora da rede controlada pelo teste; hora == null simula "sem internet". */
class RedeFalsa(var hora: Instant? = null) : RelogioRede {
    override fun obterHoraUtc(): Instant? = hora
}

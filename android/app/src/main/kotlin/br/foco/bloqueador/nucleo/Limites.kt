package br.foco.bloqueador.nucleo

import br.foco.bloqueador.BuildConfig
import java.time.Duration

/** Duração mínima e máxima de uma sessão (PLANO P1 e seção 3.3). */
data class Limites(val minima: Duration, val maxima: Duration) {
    companion object {
        /** Produção: 5 min a 12 h. */
        val Producao = Limites(Duration.ofMinutes(5), Duration.ofHours(12))

        /** Dev: 1 a 5 min, para nunca se trancar durante o desenvolvimento. */
        val Dev = Limites(Duration.ofMinutes(1), Duration.ofMinutes(5))

        /** Limites do build atual (sabor dev ou prod). */
        val atual: Limites get() = if (BuildConfig.EH_DEV) Dev else Producao
    }
}

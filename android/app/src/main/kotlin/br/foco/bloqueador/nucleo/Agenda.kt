package br.foco.bloqueador.nucleo

import java.time.*

data class Horario(val dias: Set<Int>, val inicio: Int, val fim: Int, val ligado: Boolean)
data class Agenda(val regras: List<Horario> = emptyList(), val proposta: List<Horario>? = null, val aplica: Instant? = null) {
    fun salvar(nova: List<Horario>, agora: Instant, zona: ZoneId): Agenda? = null
    fun cancelar() = Agenda(regras)
    fun vigente(agora: Instant) = this
    fun consultar(agora: Instant, zona: ZoneId, manual: Instant? = null): Pair<Boolean, Instant?> = false to null
}

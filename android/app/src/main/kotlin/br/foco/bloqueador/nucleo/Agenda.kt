package br.foco.bloqueador.nucleo

import java.time.*
import java.util.BitSet

private const val DIA = 1440
private const val SEMANA = 7 * DIA

data class Horario(val dias: Set<Int>, val inicio: Int, val fim: Int, val ligado: Boolean) {
    val duracao get() = (fim - inicio + DIA) % DIA
    val valido get() = dias.isNotEmpty() && dias.all { it in 1..7 } &&
        inicio in 0 until DIA && fim in 0 until DIA && duracao in 5..720
}

private fun List<Horario>.cobertura() = BitSet(SEMANA).also { bits ->
    for (h in this) if (h.ligado) for (dia in h.dias) {
        val de = (dia - 1) * DIA + h.inicio
        val ate = de + h.duracao
        bits.set(de, minOf(SEMANA, ate))
        if (ate > SEMANA) bits.set(0, ate - SEMANA)
    }
}

data class Agenda(val regras: List<Horario> = emptyList(), val proposta: List<Horario>? = null, val aplica: Instant? = null) {
    fun cancelar() = Agenda(regras)
    fun vigente(agora: Instant) = if (aplica != null && agora >= aplica) Agenda(proposta!!) else this

    fun salvar(nova: List<Horario>, agora: Instant, zona: ZoneId): Agenda? {
        val atual = vigente(agora)
        if (atual.aplica != null || nova.any { !it.valido }) return null
        val depois = nova.cobertura()
        val removido = atual.regras.cobertura()
        removido.andNot(depois)
        depois.or(removido)
        if (depois.cardinality() == SEMANA) return null
        if (removido.isEmpty) return Agenda(nova)
        if (atual.consultar(agora, zona).first) return null
        val extras = nova.cobertura().apply { andNot(atual.regras.cobertura()) }
        val imediata = if (extras.isEmpty) atual.regras else (atual.regras + nova).distinct()
        return Agenda(imediata, nova, agora.plusSeconds(86400))
    }

    /** Une intervalos contíguos, inclusive a passagem de domingo para segunda. */
    fun consultar(agora: Instant, zona: ZoneId, manual: Instant? = null): Pair<Boolean, Instant?> {
        val hoje = agora.atZone(zona).toLocalDate()
        val intervalos = mutableListOf<Pair<Instant, Instant>>()
        if (manual != null && manual > agora) intervalos.add(agora to manual)
        fun incluir(lista: List<Horario>, de: Instant?, ate: Instant?) {
            for (offset in -1L..15L) {
                val dia = hoje.plusDays(offset)
                for (h in lista) if (h.ligado && dia.dayOfWeek.value in h.dias) {
                    val local = dia.atStartOfDay().plusMinutes(h.inicio.toLong())
                    val inicio = maxOf(local.atZone(zona).toInstant(), de ?: Instant.MIN)
                    val fim = minOf(local.plusMinutes(h.duracao.toLong()).atZone(zona).toInstant(), ate ?: Instant.MAX)
                    if (fim > agora && fim > inicio) intervalos.add(inicio to fim)
                }
            }
        }
        incluir(regras, null, aplica)
        proposta?.let { incluir(it, aplica, null) }
        var fim = agora
        for ((inicio, limite) in intervalos.sortedBy { it.first }) {
            if (inicio > fim) return if (fim == agora) false to inicio else true to fim
            fim = maxOf(fim, limite)
        }
        return if (fim > agora) true to fim else false to null
    }
}

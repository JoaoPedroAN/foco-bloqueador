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

data class ResultadoSalvarAgenda(val agenda: Agenda?, val erro: String?)

internal fun List<Horario>.cobertura() = BitSet(SEMANA).also { bits ->
    for (h in this) if (h.ligado) for (dia in h.dias) {
        val de = (dia - 1) * DIA + h.inicio
        val ate = de + h.duracao
        bits.set(de, minOf(SEMANA, ate))
        if (ate > SEMANA) bits.set(0, ate - SEMANA)
    }
}

data class Agenda(val regras: List<Horario> = emptyList(), val proposta: List<Horario>? = null, val aplica: Instant? = null) {
    companion object {
        const val MAXIMO_REGRAS = 256
        const val JANELA_LIVRE_MINIMA_MINUTOS = 30
        const val MAX_INTERVALO_SEM_JANELA_SEGURA_MINUTOS = DIA - JANELA_LIVRE_MINIMA_MINUTOS

        const val ERRO_FORMATO = "Revise os dias, o formato e a duração."
        const val ERRO_LIMITE_REGRAS = "Máximo de 256 horários permitidos."
        const val ERRO_JANELA_SEGURA = "Deixe pelo menos 30 minutos livres seguidos a cada 24 horas para edição e desinstalação."
        const val ERRO_UNIAO_H3 = "A espera de 24 horas deixaria menos de 30 minutos livres seguidos a cada 24 horas. Deixe uma janela livre de pelo menos 30 minutos em comum com a agenda atual."
        const val ERRO_DURANTE_JANELA = "Não é possível reduzir a agenda durante um horário ativo."
        const val ERRO_PENDENCIA_ATIVA = "Já existe uma redução pendente. Cancele ou aguarde o término das 24 horas."

        fun formatoValido(regras: List<Horario>): Boolean =
            regras.size <= MAXIMO_REGRAS && regras.all { it.valido }

        /**
         * Garante pelo menos 30 minutos livres contínuos a cada 24 horas (máximo 1410 minutos contínuos
         * sem janela livre >= 30 min) sobre o anel circular semanal de 10.080 minutos.
         */
        fun temJanelaLivreSegura(bits: BitSet): Boolean {
            val bloqueados = bits.cardinality()
            if (bloqueados == 0) return true
            if (bloqueados >= SEMANA) return false

            val inicioBloqueado = bits.nextSetBit(0)
            val janelasSeguras = ArrayList<Pair<Int, Int>>()
            var inicioLivre = -1
            for (offset in 0 until SEMANA) {
                val idx = (inicioBloqueado + offset) % SEMANA
                if (!bits.get(idx)) {
                    if (inicioLivre < 0) inicioLivre = offset
                } else if (inicioLivre >= 0) {
                    val duracao = offset - inicioLivre
                    if (duracao >= JANELA_LIVRE_MINIMA_MINUTOS) {
                        janelasSeguras.add(inicioLivre to duracao)
                    }
                    inicioLivre = -1
                }
            }
            if (inicioLivre >= 0) {
                val duracao = SEMANA - inicioLivre
                if (duracao >= JANELA_LIVRE_MINIMA_MINUTOS) {
                    janelasSeguras.add(inicioLivre to duracao)
                }
            }
            if (janelasSeguras.isEmpty()) return false

            val total = janelasSeguras.size
            for (k in 0 until total) {
                val atual = janelasSeguras[k]
                val prox = janelasSeguras[(k + 1) % total]
                val distancia = if (total == 1) {
                    SEMANA - atual.second
                } else {
                    (prox.first - (atual.first + atual.second) + SEMANA) % SEMANA
                }
                if (distancia > MAX_INTERVALO_SEM_JANELA_SEGURA_MINUTOS) return false
            }
            return true
        }

        fun temJanelaLivreSegura(regras: List<Horario>): Boolean = temJanelaLivreSegura(regras.cobertura())

        fun valida(regras: List<Horario>): Boolean = formatoValido(regras) && temJanelaLivreSegura(regras)
    }

    fun cancelar() = Agenda(regras)
    fun vigente(agora: Instant) = if (aplica != null && agora >= aplica) Agenda(proposta!!) else this

    fun salvar(nova: List<Horario>, agora: Instant, zona: ZoneId): Agenda? =
        salvarDetalhado(nova, agora, zona).agenda

    fun salvarDetalhado(nova: List<Horario>, agora: Instant, zona: ZoneId): ResultadoSalvarAgenda {
        val atual = vigente(agora)
        if (atual.aplica != null) return ResultadoSalvarAgenda(null, ERRO_PENDENCIA_ATIVA)
        if (nova.size > MAXIMO_REGRAS) return ResultadoSalvarAgenda(null, ERRO_LIMITE_REGRAS)
        if (nova.any { !it.valido }) return ResultadoSalvarAgenda(null, ERRO_FORMATO)

        val destino = nova.cobertura()
        if (!temJanelaLivreSegura(destino)) return ResultadoSalvarAgenda(null, ERRO_JANELA_SEGURA)

        val atualCov = atual.regras.cobertura()
        val removido = (atualCov.clone() as BitSet).apply { andNot(destino) }
        if (removido.isEmpty) return ResultadoSalvarAgenda(Agenda(nova), null)

        if (atual.consultar(agora, zona).first) return ResultadoSalvarAgenda(null, ERRO_DURANTE_JANELA)

        val uniaoCov = (destino.clone() as BitSet).apply { or(atualCov) }
        if (!temJanelaLivreSegura(uniaoCov)) return ResultadoSalvarAgenda(null, ERRO_UNIAO_H3)

        val extras = (destino.clone() as BitSet).apply { andNot(atualCov) }
        val imediata = if (extras.isEmpty) atual.regras else (atual.regras + nova).distinct()
        if (imediata.size > MAXIMO_REGRAS) return ResultadoSalvarAgenda(null, ERRO_LIMITE_REGRAS)
        return ResultadoSalvarAgenda(Agenda(imediata, nova, agora.plusSeconds(86400)), null)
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

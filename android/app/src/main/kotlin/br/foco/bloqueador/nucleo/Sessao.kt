package br.foco.bloqueador.nucleo

import java.time.Duration
import java.time.Instant

enum class MotivoRecusa {
    MUITO_CURTA, MUITO_LONGA;

    /** Texto usado em especificacao/casos-sessao.json. */
    fun paraTexto(): String = if (this == MUITO_CURTA) "muito_curta" else "muito_longa"
}

/** Resultado de tentar iniciar uma sessão. */
data class ResultadoIniciar(val sessao: Sessao?, val motivo: MotivoRecusa?) {
    val aceita: Boolean get() = sessao != null
}

/**
 * Sessão de bloqueio (regras R1, R2, P1–P3). Não existe operação de parar: ela só termina quando o tempo acaba.
 * Enquanto o programa está ligado, o tempo vem SÓ do contador monotônico; o relógio do sistema não influi.
 * Porte fiel de `windows/Foco.Nucleo/Sessao.cs`.
 */
class Sessao private constructor(
    private val monotonico: RelogioMonotonico,
    inicio: Instant,
    fim: Instant,
    private val duracaoSegundos: Long,
    private var restanteNaAncora: Duration,
    private var ultimoHorarioSalvo: Instant,
    provisoria: Boolean = false,
    iniciadaSemRede: Boolean = false,
) {
    private var ancora: Duration = monotonico.agora

    var inicioUtc: Instant = inicio
        private set

    /** Horário absoluto previsto de término. */
    var fimUtc: Instant = fim
        private set

    /** A sessão começou sem hora da rede: o fim veio do relógio do sistema (que pode estar errado). */
    var iniciadaSemRede: Boolean = iniciadaSemRede
        private set

    /**
     * Verdadeiro quando a sessão foi restaurada SEM hora da rede: o relógio do sistema foi ignorado e ela dura
     * no máximo o que faltava ao desligar, até [ressincronizar] achar a hora da rede.
     */
    var provisoria: Boolean = provisoria
        private set

    companion object {
        fun iniciar(duracao: Duration, relogios: Relogios, limites: Limites): ResultadoIniciar {
            if (duracao < limites.minima) return ResultadoIniciar(null, MotivoRecusa.MUITO_CURTA)
            if (duracao > limites.maxima) return ResultadoIniciar(null, MotivoRecusa.MUITO_LONGA)
            val horaRede = relogios.rede.obterHoraUtc()
            val inicio = horaRede ?: relogios.sistema.agoraUtc
            val sessao = Sessao(
                relogios.monotonico, inicio, inicio + duracao,
                duracao.seconds, duracao, inicio, iniciadaSemRede = horaRede == null,
            )
            return ResultadoIniciar(sessao, null)
        }

        /**
         * Reconstrói a sessão depois de um reinício. Com hora da rede: restante = fim − hora da rede.
         * Sem rede: o relógio do sistema é IGNORADO (adiantá-lo não pode encerrar a sessão) e vale o último
         * horário salvo; a sessão fica [provisoria] até [ressincronizar] encontrar a hora da rede.
         */
        fun restaurar(estado: EstadoSessao, relogios: Relogios): Sessao {
            val horaRede = relogios.rede.obterHoraUtc()
            val confiavel = horaRede != null && !estado.iniciadaSemRede
            val agora = if (confiavel) horaRede!! else estado.ultimoHorarioUtc
            return Sessao(
                relogios.monotonico, estado.inicioUtc, estado.fimUtc, estado.duracaoSegundos,
                restanteEntre(estado.fimUtc, agora, estado.duracaoSegundos), estado.ultimoHorarioUtc,
                !confiavel, estado.iniciadaSemRede,
            )
        }

        private fun restanteEntre(fim: Instant, agora: Instant, duracaoSegundos: Long): Duration {
            val restante = Duration.between(agora, fim)
            val duracao = Duration.ofSeconds(duracaoSegundos)
            if (restante.isNegative) return Duration.ZERO
            return if (restante > duracao) duracao else restante
        }
    }

    /**
     * Se a sessão está provisória e agora há hora da rede, recalcula o restante = fim − hora da rede
     * (entre 0 e a duração) e deixa de ser provisória. Sem rede, ou numa sessão normal, não muda nada.
     */
    fun ressincronizar(relogios: Relogios) {
        if (!provisoria && !iniciadaSemRede) return
        val horaRede = relogios.rede.obterHoraUtc() ?: return
        if (iniciadaSemRede) {
            // O fim não é confiável: o restante (monotônico) fica como está e só o fim absoluto é refeito.
            reancorarFim(relogios)
            provisoria = false
            return
        }
        val novo = restanteEntre(fimUtc, horaRede, duracaoSegundos)
        val atual = tempoRestante
        restanteNaAncora = if (novo < atual) novo else atual // a rede nunca alonga a sessão: só a encurta
        ancora = monotonico.agora
        provisoria = false
    }

    /**
     * Sessão iniciada sem rede: quando a hora da rede aparece, refaz fim = hora da rede + tempo restante
     * (o tempo que falta, medido pelo contador monotônico, não muda). Devolve true se refez.
     */
    fun reancorarFim(relogios: Relogios): Boolean {
        if (!iniciadaSemRede) return false
        val horaRede = relogios.rede.obterHoraUtc() ?: return false
        fimUtc = horaRede + tempoRestante
        inicioUtc = fimUtc - Duration.ofSeconds(duracaoSegundos)
        ultimoHorarioSalvo = horaRede
        iniciadaSemRede = false
        return true
    }

    /** Tempo que falta (nunca negativo, nunca maior do que no instante da âncora). */
    val tempoRestante: Duration
        get() {
            var decorrido = monotonico.agora - ancora
            if (decorrido.isNegative) decorrido = Duration.ZERO
            val restante = restanteNaAncora - decorrido
            return if (restante.isNegative) Duration.ZERO else restante
        }

    /** Verdadeiro enquanto ainda falta tempo. Vira falso sozinha, sem ninguém pedir. */
    val ativa: Boolean get() = !tempoRestante.isZero

    /** Foto do estado para gravar. O "último horário" é estimado pelo monotônico, não pelo relógio do sistema. */
    fun gerarEstado(): EstadoSessao {
        val estimado = fimUtc - tempoRestante
        return EstadoSessao(inicioUtc, fimUtc, duracaoSegundos, maxOf(ultimoHorarioSalvo, estimado), iniciadaSemRede)
    }
}

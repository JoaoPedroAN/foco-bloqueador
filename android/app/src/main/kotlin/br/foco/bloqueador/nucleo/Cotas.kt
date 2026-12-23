package br.foco.bloqueador.nucleo

import java.time.Duration
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.util.Locale

/** Alvos elegíveis para cota diária. Categoria, ListaExterna e Redirecionamento NÃO existem por construção. */
enum class TipoAlvoCota(val texto: String) {
    GRUPO("grupo"),
    DOMINIO("dominio"),
    PROCESSO("processo"),
    PACOTE("pacote");

    companion object {
        fun deTexto(valor: String?): TipoAlvoCota? =
            entries.firstOrNull { it.texto == valor?.trim()?.lowercase(Locale.ROOT) }
    }
}

object LimitesCota {
    const val MINIMO_MINUTOS = 1
    const val MAXIMO_MINUTOS = 180
    const val MAXIMO_REGRAS = 64
    const val INTERVALO_CHECKPOINT_SEGUNDOS = 10L
    const val PENALIDADE_REINICIO_OFFLINE_SEGUNDOS = 10L
}

data class RegraCota(
    val tipo: TipoAlvoCota,
    val alvo: String,
    val minutosDiarios: Int,
) {
    val chave: String get() = "${tipo.texto}:$alvo"
    val limiteSegundos: Long get() = minutosDiarios.toLong() * 60L

    companion object {
        private val regexGrupo = Regex("^[a-z0-9][a-z0-9\\-]{0,62}$")

        fun normalizarAlvo(tipo: TipoAlvoCota, bruto: String?): String? {
            if (bruto.isNullOrBlank()) return null
            return when (tipo) {
                TipoAlvoCota.GRUPO -> bruto.trim().lowercase(Locale.ROOT).takeIf { regexGrupo.matches(it) }
                TipoAlvoCota.DOMINIO -> Dominios.normalizar(bruto)
                TipoAlvoCota.PROCESSO -> ItemLista.criar(TipoItem.PROCESSO_WINDOWS, bruto)?.valor
                TipoAlvoCota.PACOTE -> ItemLista.criar(TipoItem.PACOTE_ANDROID, bruto)?.valor
            }
        }

        fun criar(tipo: TipoAlvoCota, alvoBruto: String?, minutosDiarios: Int): RegraCota? {
            val norm = normalizarAlvo(tipo, alvoBruto) ?: return null
            return RegraCota(tipo, norm, minutosDiarios)
        }
    }
}

data class CotaAtiva(
    val chave: String,
    val iniciadoEmUtc: Instant,
    val ultimoCheckpointUtc: Instant,
)

data class EstadoDiaCotas(
    val dataLocal: String,
    val proximoResetMinimoUtc: Instant,
    val ultimaHoraUtc: Instant,
    val semRedeNoDia: Boolean = false,
    val consumidoSegundos: Map<String, Long> = emptyMap(),
    val ativos: List<CotaAtiva> = emptyList(),
)

data class RegistroCotas(
    val versao: Int = 1,
    val regras: List<RegraCota> = emptyList(),
    val dia: EstadoDiaCotas? = null,
)

/**
 * Exceções ativas de cota no instante atual.
 * Defesa em profundidade (Camada 4): recusa SEMPRE qualquer domínio de pornografia, SafeSearch ou app adulto.
 */
data class ExcecoesCotaAtivas(
    val dominiosLiberados: Set<String> = emptySet(),
    val processosLiberados: Set<String> = emptySet(),
    val pacotesLiberados: Set<String> = emptySet(),
) {
    companion object {
        val VAZIA = ExcecoesCotaAtivas()
    }

    val vazia: Boolean get() = dominiosLiberados.isEmpty() && processosLiberados.isEmpty() && pacotesLiberados.isEmpty()

    fun permiteDominio(host: String?, dominiosPornoExternos: Set<String>? = null): Boolean {
        val h = Dominios.normalizar(host) ?: return false
        if (ClassificadorPornografia.ehDominioProibidoParaCota(h, dominiosPornoExternos)) return false
        return ClassificadorPornografia.contemComSubdominio(dominiosLiberados, h)
    }

    fun permiteProcesso(processo: String?): Boolean {
        val p = ItemLista.criar(TipoItem.PROCESSO_WINDOWS, processo)?.valor ?: return false
        if (ClassificadorPornografia.ehAppPornografia(p)) return false
        return p in processosLiberados
    }

    fun permitePacote(pacote: String?): Boolean {
        val p = ItemLista.criar(TipoItem.PACOTE_ANDROID, pacote)?.valor ?: return false
        if (ClassificadorPornografia.ehAppPornografia(p)) return false
        return p in pacotesLiberados
    }
}

data class ResumoItemCota(
    val tipo: TipoAlvoCota,
    val alvo: String,
    val chave: String,
    val nomeExibicao: String,
    val minutosDiarios: Int,
    val consumidoSegundos: Long,
    val restanteSegundos: Long,
    val emUso: Boolean,
)

data class ResultadoCota(
    val aceita: Boolean,
    val codigo: String? = null,
    val mensagem: String? = null,
)

data class ResultadoAvancoCotas(
    val houveExpiracao: Boolean = false,
    val precisaGravar: Boolean = false,
    val mudouExcecoes: Boolean = false,
)

/**
 * Motor puro de Cotas Diárias Permitidas (sem dependências do framework Android).
 * - Contagem monotônica (imune a alteração do relógio civil).
 * - Virada de dia local protegida contra manipulação de relógio e troca de fuso (`proximoResetMinimoUtc`).
 * - Bloqueio absoluto de pornografia e SafeSearch em validação, restauração e cálculo de exceções.
 */
class MotorCotas(
    private val relogios: Relogios,
    private val zona: () -> ZoneId = { ZoneId.systemDefault() },
    private val dominiosPornoExternos: () -> Set<String> = { emptySet() },
) {
    private data class SessaoCotaEmUso(
        val chave: String,
        val iniciadoEmUtc: Instant,
        var ultimoCheckpointUtc: Instant,
        var ancoraMono: Duration,
    )

    private var regrasInternas: List<RegraCota> = emptyList()
    private var dataLocal: LocalDate
    private var proximoResetMinimoUtc: Instant
    private var ultimaHoraUtc: Instant
    private var semRedeNoDia: Boolean
    private var ultimaAncoraMono: Duration
    private var ultimoCheckpointMono: Duration
    private var expiracaoPendente: Boolean = false
    private var gravacaoPendente: Boolean = false
    private val consumidoSegundos = LinkedHashMap<String, Long>()
    private val ativos = LinkedHashMap<String, SessaoCotaEmUso>()

    init {
        val mono = relogios.monotonico.agora
        val rede = relogios.rede.obterHoraUtc()
        val agora = rede ?: relogios.sistema.agoraUtc
        val fuso = zona()
        val dia = agora.atZone(fuso).toLocalDate()
        dataLocal = dia
        proximoResetMinimoUtc = proximaMeiaNoiteUtc(dia, fuso)
        ultimaHoraUtc = agora
        semRedeNoDia = rede == null
        ultimaAncoraMono = mono
        ultimoCheckpointMono = mono
    }

    val regras: List<RegraCota> get() = regrasInternas

    /** Verdadeiro quando o dia ainda depende de confirmação da hora da rede (ex.: após boot offline). */
    val precisaHoraRede: Boolean
        get() = semRedeNoDia && relogios.rede.obterHoraUtc() == null

    fun consumirExpiracaoPendente(): Boolean {
        val v = expiracaoPendente
        expiracaoPendente = false
        return v
    }

    fun consumirGravacaoPendente(): Boolean {
        val v = gravacaoPendente
        gravacaoPendente = false
        return v
    }

    private fun proximaMeiaNoiteUtc(dia: LocalDate, fuso: ZoneId): Instant =
        dia.plusDays(1).atStartOfDay(fuso).toInstant()

    /**
     * Restaura estado vindo de `cotas.json` após reinício/queda:
     * - Aplica penalidade de tempo decorrido (ou mínimo de 10 s offline) em qualquer cota que estava ativa;
     * - Retorna todas as cotas pausadas (`ativos` vazio) para nunca conceder acesso livre após reinício;
     * - Sem rede no reboot, mantém âncora em `dia.ultimaHoraUtc` ignorando `RelogioSistema` (anti-burla de data).
     */
    fun restaurarAposReinicio(registro: RegistroCotas, lista: ListaBloqueio): Boolean {
        val porno = dominiosPornoExternos()
        regrasInternas = filtrarRegrasSeguras(registro.regras, lista, porno)
        ativos.clear()
        consumidoSegundos.clear()
        expiracaoPendente = false
        gravacaoPendente = false

        val mono = relogios.monotonico.agora
        val horaRede = relogios.rede.obterHoraUtc()
        val fuso = zona()
        val diaSalvo = registro.dia
        var precisaGravar = false

        if (diaSalvo == null) {
            val agora = horaRede ?: relogios.sistema.agoraUtc
            val dia = agora.atZone(fuso).toLocalDate()
            dataLocal = dia
            proximoResetMinimoUtc = proximaMeiaNoiteUtc(dia, fuso)
            ultimaHoraUtc = agora
            semRedeNoDia = horaRede == null
            ultimaAncoraMono = mono
            ultimoCheckpointMono = mono
            return false
        }

        val dataParseada = LocalDate.parse(diaSalvo.dataLocal)
        dataLocal = dataParseada
        proximoResetMinimoUtc = diaSalvo.proximoResetMinimoUtc
        ultimaHoraUtc = diaSalvo.ultimaHoraUtc
        semRedeNoDia = diaSalvo.semRedeNoDia || horaRede == null
        ultimaAncoraMono = mono
        ultimoCheckpointMono = mono

        for ((k, v) in diaSalvo.consumidoSegundos) {
            consumidoSegundos[k] = v.coerceAtLeast(0L)
        }

        if (diaSalvo.ativos.isNotEmpty()) {
            precisaGravar = true
            val regrasPorChave = regrasInternas.associateBy { it.chave }
            for (ativo in diaSalvo.ativos) {
                val decorrido = if (horaRede != null) {
                    maxOf(
                        LimitesCota.PENALIDADE_REINICIO_OFFLINE_SEGUNDOS,
                        Duration.between(ativo.ultimoCheckpointUtc, horaRede).seconds,
                    )
                } else {
                    LimitesCota.PENALIDADE_REINICIO_OFFLINE_SEGUNDOS
                }
                val anterior = consumidoSegundos[ativo.chave] ?: 0L
                val regra = regrasPorChave[ativo.chave]
                val teto = regra?.limiteSegundos ?: Long.MAX_VALUE
                consumidoSegundos[ativo.chave] = minOf(teto, anterior + decorrido)
            }
        }

        val agoraConfiavel = if (horaRede != null) {
            semRedeNoDia = false
            maxOf(horaRede, ultimaHoraUtc)
        } else {
            ultimaHoraUtc
        }
        ultimaHoraUtc = agoraConfiavel
        if (aplicarViradaDeDiaSeDevida(agoraConfiavel, fuso, horaRede == null)) {
            precisaGravar = true
        }
        return precisaGravar
    }

    private fun filtrarRegrasSeguras(
        candidatas: List<RegraCota>,
        lista: ListaBloqueio,
        porno: Set<String>,
    ): List<RegraCota> {
        val aceitas = mutableListOf<RegraCota>()
        val expansoes = mutableListOf<ExpansaoCota>()
        val chaves = HashSet<String>()
        for (r in candidatas) {
            if (aceitas.size >= LimitesCota.MAXIMO_REGRAS) break
            if (r.minutosDiarios !in LimitesCota.MINIMO_MINUTOS..LimitesCota.MAXIMO_MINUTOS) continue
            val norm = RegraCota.criar(r.tipo, r.alvo, r.minutosDiarios) ?: continue
            if (norm.chave in chaves) continue
            if (ClassificadorPornografia.ehAlvoProibidoParaCota(norm.tipo, norm.alvo, lista, porno)) continue
            if (norm.tipo == TipoAlvoCota.GRUPO && lista.grupos.none { it.id == norm.alvo }) continue
            if (norm.tipo == TipoAlvoCota.PACOTE &&
                (norm.alvo in DecisorDeApps.ESSENCIAIS || DecisorDeConfiguracoes.reconhecePacote(norm.alvo))
            ) continue
            val exp = ServicosRelacionados.expandir(norm, lista)
            if (expansoes.any { ServicosRelacionados.seSobrepoem(it, exp) }) continue
            chaves += norm.chave
            aceitas += norm
            expansoes += exp
        }
        return aceitas
    }

    private fun atualizarRelogioConfiavel(): Pair<Instant, Boolean> {
        val mono = relogios.monotonico.agora
        val delta = (mono - ultimaAncoraMono).let { if (it.isNegative) Duration.ZERO else it }
        val horaRede = relogios.rede.obterHoraUtc()
        val agoraConfiavel = if (horaRede != null) {
            semRedeNoDia = false
            maxOf(horaRede, ultimaHoraUtc)
        } else {
            ultimaHoraUtc + delta
        }
        ultimaHoraUtc = agoraConfiavel
        ultimaAncoraMono = mono
        return agoraConfiavel to (horaRede == null)
    }

    private fun aplicarViradaDeDiaSeDevida(agoraConfiavel: Instant, fuso: ZoneId, semRedeAgora: Boolean): Boolean {
        val diaAtual = agoraConfiavel.atZone(fuso).toLocalDate()
        if (!diaAtual.isAfter(dataLocal) || agoraConfiavel.isBefore(proximoResetMinimoUtc)) {
            return false
        }
        val tinhaAtivos = ativos.isNotEmpty()
        dataLocal = diaAtual
        proximoResetMinimoUtc = proximaMeiaNoiteUtc(diaAtual, fuso)
        semRedeNoDia = semRedeAgora
        consumidoSegundos.clear()
        ativos.clear()
        gravacaoPendente = true
        if (tinhaAtivos) expiracaoPendente = true
        return true
    }

    private fun contabilizarAtivosNoMonotonico(agoraConfiavel: Instant): Triple<Boolean, Boolean, Boolean> {
        if (ativos.isEmpty()) return Triple(false, false, false)
        val mono = relogios.monotonico.agora
        val regrasPorChave = regrasInternas.associateBy { it.chave }
        var houveExpiracao = false
        var mudouExcecoes = false
        var precisaGravar = false
        val expiradas = mutableListOf<String>()

        for ((chave, sessao) in ativos) {
            val regra = regrasPorChave[chave]
            if (regra == null) {
                expiradas += chave
                houveExpiracao = true
                mudouExcecoes = true
                precisaGravar = true
                continue
            }
            val decorridoMs = (mono - sessao.ancoraMono).toMillis().coerceAtLeast(0L)
            val segs = decorridoMs / 1000L
            if (segs > 0L) {
                sessao.ancoraMono = sessao.ancoraMono.plusSeconds(segs)
                val anterior = consumidoSegundos[chave] ?: 0L
                val novo = minOf(regra.limiteSegundos, anterior + segs)
                consumidoSegundos[chave] = novo
                if (novo >= regra.limiteSegundos) {
                    expiradas += chave
                    houveExpiracao = true
                    mudouExcecoes = true
                    precisaGravar = true
                }
            }
        }
        for (chave in expiradas) ativos.remove(chave)

        if (ativos.isNotEmpty() && (mono - ultimoCheckpointMono).seconds >= LimitesCota.INTERVALO_CHECKPOINT_SEGUNDOS) {
            ultimoCheckpointMono = mono
            for (sessao in ativos.values) sessao.ultimoCheckpointUtc = agoraConfiavel
            precisaGravar = true
        } else if (precisaGravar) {
            ultimoCheckpointMono = mono
        }

        if (houveExpiracao) expiracaoPendente = true
        if (precisaGravar) gravacaoPendente = true
        return Triple(houveExpiracao, precisaGravar, mudouExcecoes)
    }

    /**
     * Avança o motor de cotas (chamado a cada 1 s no serviço e antes de decisões).
     * - Fora de bloqueio, em sessão corrompida ou com tela apagada/bloqueada: auto-pausa todas as cotas ativas.
     * - Durante bloqueio com tela ativa: consome pelo relógio monotônico, persiste a cada 10 s e rebloqueia ao zerar.
     */
    fun avancar(
        bloqueioAtivo: Boolean,
        corrompida: Boolean = false,
        telaInterativa: Boolean = true,
    ): ResultadoAvancoCotas {
        val (agoraConfiavel, semRedeAgora) = atualizarRelogioConfiavel()
        val fuso = zona()
        val tinhaAtivos = ativos.isNotEmpty()
        var mudouExcecoes = false

        if (aplicarViradaDeDiaSeDevida(agoraConfiavel, fuso, semRedeAgora)) {
            if (tinhaAtivos) mudouExcecoes = true
        }

        if (ativos.isNotEmpty()) {
            if (!bloqueioAtivo || corrompida || !telaInterativa) {
                // Auto-pausa imediata sem cobrar tempo posterior ao fim do bloqueio ou apagamento de tela.
                ativos.clear()
                ultimoCheckpointMono = relogios.monotonico.agora
                gravacaoPendente = true
                mudouExcecoes = true
            } else {
                val (_, _, mud) = contabilizarAtivosNoMonotonico(agoraConfiavel)
                if (mud) mudouExcecoes = true
            }
        }

        val exp = consumirExpiracaoPendente()
        val grav = consumirGravacaoPendente()
        return ResultadoAvancoCotas(
            houveExpiracao = exp,
            precisaGravar = grav,
            mudouExcecoes = mudouExcecoes || exp,
        )
    }

    fun pausarTodas(bloqueioAtivo: Boolean = false, corrompida: Boolean = false): Boolean {
        val (agoraConfiavel, semRedeAgora) = atualizarRelogioConfiavel()
        if (bloqueioAtivo && !corrompida && ativos.isNotEmpty()) {
            contabilizarAtivosNoMonotonico(agoraConfiavel)
        }
        aplicarViradaDeDiaSeDevida(agoraConfiavel, zona(), semRedeAgora)
        if (ativos.isEmpty()) return false
        ativos.clear()
        ultimoCheckpointMono = relogios.monotonico.agora
        return true
    }

    fun salvarRegras(
        novas: List<RegraCota>,
        lista: ListaBloqueio,
        bloqueioAtivo: Boolean,
        corrompida: Boolean = false,
    ): ResultadoCota {
        val (agoraConfiavel, semRedeAgora) = atualizarRelogioConfiavel()
        if (bloqueioAtivo && !corrompida && ativos.isNotEmpty()) {
            contabilizarAtivosNoMonotonico(agoraConfiavel)
        }
        aplicarViradaDeDiaSeDevida(agoraConfiavel, zona(), semRedeAgora)

        if (novas.size > LimitesCota.MAXIMO_REGRAS) {
            return ResultadoCota(false, "limite_regras", "Máximo de ${LimitesCota.MAXIMO_REGRAS} cotas diárias permitidas.")
        }

        val porno = dominiosPornoExternos()
        val normalizadas = ArrayList<RegraCota>(novas.size)
        val expansoes = ArrayList<ExpansaoCota>(novas.size)
        val chavesVistas = HashSet<String>()

        for (bruta in novas) {
            if (bruta.minutosDiarios !in LimitesCota.MINIMO_MINUTOS..LimitesCota.MAXIMO_MINUTOS) {
                return ResultadoCota(
                    false,
                    "duracao_invalida",
                    "Escolha entre ${LimitesCota.MINIMO_MINUTOS} e ${LimitesCota.MAXIMO_MINUTOS} minutos por dia.",
                )
            }
            val regra = RegraCota.criar(bruta.tipo, bruta.alvo, bruta.minutosDiarios)
                ?: return ResultadoCota(false, "alvo_invalido", "Alvo inválido para cota diária.")

            if (ClassificadorPornografia.ehAlvoProibidoParaCota(regra.tipo, regra.alvo, lista, porno)) {
                return ResultadoCota(
                    false,
                    ClassificadorPornografia.CODIGO_PORNOGRAFIA_PROIBIDA,
                    ClassificadorPornografia.ERRO_PORNOGRAFIA_PROIBIDA,
                )
            }
            if (regra.tipo == TipoAlvoCota.PACOTE &&
                (regra.alvo in DecisorDeApps.ESSENCIAIS || DecisorDeConfiguracoes.reconhecePacote(regra.alvo))
            ) {
                return ResultadoCota(false, "alvo_protegido", "Este app essencial do sistema não pode receber cota.")
            }
            if (regra.tipo == TipoAlvoCota.GRUPO && lista.grupos.none { it.id == regra.alvo }) {
                return ResultadoCota(false, "grupo_inexistente", "Grupo não encontrado na lista de bloqueio.")
            }
            if (!chavesVistas.add(regra.chave)) {
                return ResultadoCota(false, "duplicada", "Já existe uma cota para este alvo.")
            }
            val exp = ServicosRelacionados.expandir(regra, lista)
            if (expansoes.any { ServicosRelacionados.seSobrepoem(it, exp) }) {
                return ResultadoCota(
                    false,
                    "sobreposicao",
                    "Cotas não podem se sobrepor para o mesmo site, app ou família de serviços.",
                )
            }
            normalizadas += regra
            expansoes += exp
        }

        if (bloqueioAtivo || corrompida) {
            val atuaisPorChave = regrasInternas.associateBy { it.chave }
            for (nova in normalizadas) {
                val anterior = atuaisPorChave[nova.chave]
                if (anterior == null || nova.minutosDiarios > anterior.minutosDiarios) {
                    return ResultadoCota(
                        false,
                        "bloqueio_ativo",
                        "Cotas só podem ser criadas ou aumentadas fora do bloqueio.",
                    )
                }
            }
        }

        regrasInternas = normalizadas
        val novasPorChave = normalizadas.associateBy { it.chave }
        val removerAtivos = ativos.keys.filter { chave ->
            val nova = novasPorChave[chave]
            nova == null || (consumidoSegundos[chave] ?: 0L) >= nova.limiteSegundos
        }
        for (chave in removerAtivos) ativos.remove(chave)
        return ResultadoCota(true)
    }

    fun ativar(
        tipo: TipoAlvoCota,
        alvo: String,
        lista: ListaBloqueio,
        bloqueioAtivo: Boolean,
        corrompida: Boolean = false,
    ): ResultadoCota {
        val (agoraConfiavel, semRedeAgora) = atualizarRelogioConfiavel()
        if (bloqueioAtivo && !corrompida && ativos.isNotEmpty()) {
            contabilizarAtivosNoMonotonico(agoraConfiavel)
        }
        aplicarViradaDeDiaSeDevida(agoraConfiavel, zona(), semRedeAgora)

        val norm = RegraCota.normalizarAlvo(tipo, alvo)
            ?: return ResultadoCota(false, "alvo_invalido", "Alvo inválido para cota diária.")
        val porno = dominiosPornoExternos()
        if (ClassificadorPornografia.ehAlvoProibidoParaCota(tipo, norm, lista, porno)) {
            return ResultadoCota(
                false,
                ClassificadorPornografia.CODIGO_PORNOGRAFIA_PROIBIDA,
                ClassificadorPornografia.ERRO_PORNOGRAFIA_PROIBIDA,
            )
        }
        if (corrompida) {
            return ResultadoCota(false, "sessao_corrompida", "Não é possível usar cota enquanto a sessão estiver em modo de proteção.")
        }
        if (!bloqueioAtivo) {
            return ResultadoCota(false, "fora_do_bloqueio", "Cotas só podem ser usadas durante um bloqueio ativo.")
        }
        val chave = "${tipo.texto}:$norm"
        val regra = regrasInternas.firstOrNull { it.chave == chave }
            ?: return ResultadoCota(false, "cota_nao_encontrada", "Nenhuma cota configurada para este alvo.")
        val consumido = consumidoSegundos[chave] ?: 0L
        if (consumido >= regra.limiteSegundos) {
            return ResultadoCota(false, "cota_esgotada", "Cota diária esgotada. Ela será reiniciada amanhã.")
        }
        if (chave !in ativos) {
            val mono = relogios.monotonico.agora
            ativos[chave] = SessaoCotaEmUso(chave, agoraConfiavel, agoraConfiavel, mono)
            ultimoCheckpointMono = mono
        }
        return ResultadoCota(true)
    }

    fun pausar(
        tipo: TipoAlvoCota,
        alvo: String,
        bloqueioAtivo: Boolean = true,
        corrompida: Boolean = false,
    ): ResultadoCota {
        val (agoraConfiavel, semRedeAgora) = atualizarRelogioConfiavel()
        if (bloqueioAtivo && !corrompida && ativos.isNotEmpty()) {
            contabilizarAtivosNoMonotonico(agoraConfiavel)
        }
        aplicarViradaDeDiaSeDevida(agoraConfiavel, zona(), semRedeAgora)

        val norm = RegraCota.normalizarAlvo(tipo, alvo)
            ?: return ResultadoCota(false, "alvo_invalido", "Alvo inválido.")
        val chave = "${tipo.texto}:$norm"
        ativos.remove(chave)
        ultimoCheckpointMono = relogios.monotonico.agora
        return ResultadoCota(true)
    }

    fun calcularExcecoes(
        lista: ListaBloqueio,
        bloqueioAtivo: Boolean,
        corrompida: Boolean = false,
    ): ExcecoesCotaAtivas {
        if (!bloqueioAtivo || corrompida || ativos.isEmpty()) return ExcecoesCotaAtivas.VAZIA
        val porno = dominiosPornoExternos()
        val dominios = LinkedHashSet<String>()
        val processos = LinkedHashSet<String>()
        val pacotes = LinkedHashSet<String>()
        val regrasPorChave = regrasInternas.associateBy { it.chave }

        for (chave in ativos.keys) {
            val regra = regrasPorChave[chave] ?: continue
            if ((consumidoSegundos[chave] ?: 0L) >= regra.limiteSegundos) continue
            if (ClassificadorPornografia.ehAlvoProibidoParaCota(regra.tipo, regra.alvo, lista, porno)) continue
            val exp = ServicosRelacionados.expandir(regra, lista)
            for (d in exp.dominios) {
                if (!ClassificadorPornografia.ehDominioProibidoParaCota(d, porno)) dominios += d
            }
            for (p in exp.processos) {
                if (!ClassificadorPornografia.ehAppPornografia(p)) processos += p
            }
            for (pkg in exp.pacotes) {
                if (!ClassificadorPornografia.ehAppPornografia(pkg)) pacotes += pkg
            }
        }
        return ExcecoesCotaAtivas(dominios, processos, pacotes)
    }

    fun resumo(lista: ListaBloqueio, bloqueioAtivo: Boolean = false, corrompida: Boolean = false): List<ResumoItemCota> {
        val (agoraConfiavel, semRedeAgora) = atualizarRelogioConfiavel()
        if (bloqueioAtivo && !corrompida && ativos.isNotEmpty()) {
            contabilizarAtivosNoMonotonico(agoraConfiavel)
        }
        aplicarViradaDeDiaSeDevida(agoraConfiavel, zona(), semRedeAgora)
        val nomesGrupos = lista.grupos.associate { it.id to it.nome.ifBlank { it.id } }
        return regrasInternas.map { r ->
            val consumido = (consumidoSegundos[r.chave] ?: 0L).coerceAtLeast(0L)
            val restante = (r.limiteSegundos - consumido).coerceAtLeast(0L)
            val nome = if (r.tipo == TipoAlvoCota.GRUPO) nomesGrupos[r.alvo] ?: r.alvo else r.alvo
            ResumoItemCota(
                tipo = r.tipo,
                alvo = r.alvo,
                chave = r.chave,
                nomeExibicao = nome,
                minutosDiarios = r.minutosDiarios,
                consumidoSegundos = consumido,
                restanteSegundos = restante,
                emUso = r.chave in ativos && restante > 0L,
            )
        }
    }

    /** Encontra a regra de cota elegível para um app ou domínio bloqueado (nunca retorna pornografia/SafeSearch). */
    fun cotaParaAlvo(
        pacote: String?,
        dominio: String?,
        lista: ListaBloqueio,
        bloqueioAtivo: Boolean,
        corrompida: Boolean = false,
    ): ResumoItemCota? {
        if (!bloqueioAtivo || corrompida) return null
        val porno = dominiosPornoExternos()
        val itens = resumo(lista, bloqueioAtivo, corrompida)

        if (!pacote.isNullOrBlank()) {
            val pkg = ItemLista.criar(TipoItem.PACOTE_ANDROID, pacote)?.valor ?: return null
            if (ClassificadorPornografia.ehAppPornografia(pkg) ||
                pkg in DecisorDeApps.ESSENCIAIS ||
                DecisorDeConfiguracoes.reconhecePacote(pkg)
            ) return null
            for (item in itens) {
                val regra = RegraCota(item.tipo, item.alvo, item.minutosDiarios)
                if (regra.tipo != TipoAlvoCota.PACOTE && regra.tipo != TipoAlvoCota.GRUPO) continue
                if (ClassificadorPornografia.ehAlvoProibidoParaCota(regra.tipo, regra.alvo, lista, porno)) continue
                val exp = ServicosRelacionados.expandir(regra, lista)
                if (pkg in exp.pacotes) return item
            }
        }

        if (!dominio.isNullOrBlank()) {
            val host = Dominios.normalizar(dominio) ?: return null
            if (ClassificadorPornografia.ehDominioProibidoParaCota(host, porno)) return null
            for (item in itens) {
                val regra = RegraCota(item.tipo, item.alvo, item.minutosDiarios)
                if (regra.tipo != TipoAlvoCota.DOMINIO &&
                    regra.tipo != TipoAlvoCota.GRUPO &&
                    regra.tipo != TipoAlvoCota.PACOTE
                ) continue
                if (ClassificadorPornografia.ehAlvoProibidoParaCota(regra.tipo, regra.alvo, lista, porno)) continue
                val exp = ServicosRelacionados.expandir(regra, lista)
                if (ClassificadorPornografia.contemComSubdominio(exp.dominios, host)) return item
            }
        }
        return null
    }

    fun gerarRegistro(): RegistroCotas {
        val ativosPersistidos = ativos.values.map {
            CotaAtiva(it.chave, it.iniciadoEmUtc, ultimaHoraUtc)
        }
        return RegistroCotas(
            versao = 1,
            regras = regrasInternas.toList(),
            dia = EstadoDiaCotas(
                dataLocal = dataLocal.toString(),
                proximoResetMinimoUtc = proximoResetMinimoUtc,
                ultimaHoraUtc = ultimaHoraUtc,
                semRedeNoDia = semRedeNoDia,
                consumidoSegundos = LinkedHashMap(consumidoSegundos),
                ativos = ativosPersistidos,
            ),
        )
    }
}

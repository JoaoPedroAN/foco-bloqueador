package br.foco.bloqueador.nucleo

import java.io.File
import java.time.Duration
import java.time.Instant
import java.time.ZoneId

data class RespostaIniciar(val aceita: Boolean, val motivo: String?)

/**
 * O "cérebro" do serviço do Android, sem Android: guarda a sessão, a agenda, a lista e as cotas em arquivos,
 * grava o estado periodicamente, trata `sessao.json` ilegível (máximo 12 h), coloca agenda legada insegura
 * em quarentena sem destravar sessão manual, e ressincroniza com a hora da rede.
 * Nenhuma operação encerra a sessão: ela só acaba com o tempo. Equivalente ao `MotorServico` do Windows.
 */
class ControleSessao(
    private val pasta: File,
    private val relogios: Relogios,
    private val limites: Limites,
    private val listaPadrao: () -> ListaBloqueio,
    private val log: (String) -> Unit,
    /** Pede ao relógio de rede para buscar a hora da internet (pode demorar; quem chama decide a thread). */
    private val atualizarRede: (() -> Unit)? = null,
    private val intervaloGravacao: Duration = Duration.ofMinutes(1),
    private val agendaHabilitada: Boolean = true,
    private val intervaloRede: Duration = Duration.ofSeconds(30),
    private val dominiosPornoExternos: () -> Set<String> = { emptySet() },
    private val aoExpirarCota: (() -> Unit)? = null,
    private val zonaFornecida: (() -> ZoneId)? = null,
) {
    companion object {
        /** Com o sessao.json ilegível, o bloqueio dura no máximo isto depois da última gravação do arquivo. */
        val LIMITE_SESSAO_CORROMPIDA: Duration = Duration.ofHours(12)
    }

    @Volatile internal var instanteSimulado: Instant? = null
    private val arquivoAgenda = File(pasta, "agenda.json")
    private val repoAgenda = RepositorioAgenda(arquivoAgenda)
    private var horarios: Agenda? = null
    private val zona get() = zonaFornecida?.invoke() ?: ZoneId.systemDefault()

    var agendaLegadaEmQuarentena: Boolean = false
        private set

    private val arquivoSessao = File(pasta, "sessao.json")
    private val arquivoLista = File(pasta, "lista.json")
    private val arquivoCotas = File(pasta, "cotas.json")
    private val repoSessao = RepositorioSessao(arquivoSessao)
    private val repoLista = RepositorioLista(arquivoLista)
    private val repoCotas = RepositorioCotas(arquivoCotas)
    private val trava = Any()

    private var motorCotasInterno: MotorCotas? = null
    private var pausouComTelaApagada = false

    var sessao: Sessao? = null
        private set
    private var corrompidaAte: Instant? = null
    private var ultimaGravacao: Duration? = null
    private var fimGravado = false
    private var ultimaTentativaRede: Duration? = null
    private var listaCache: ListaBloqueio? = null
    private var listaModificada = -1L

    private fun gravarAgenda(nova: Agenda): Boolean = try {
        repoAgenda.salvar(nova)
        horarios = nova
        true
    } catch (_: java.io.IOException) {
        log("Falha ao salvar agenda.")
        false
    }

    fun agenda(): Agenda = agendaDisponivel() ?: Agenda()

    /**
     * Sem leitura confiável por erro de I/O ou sintaxe JSON, não substitui o arquivo nem cancela verificações.
     * Se um `agenda.json` legado/adulterado for legível porém violar a janela mínima de segurança (30 min/24 h),
     * faz backup em `agenda.json.corrompida` e zera apenas a agenda (mantendo eventual sessão manual ativa).
     */
    internal fun agendaDisponivel(): Agenda? = synchronized(trava) {
        if (!agendaHabilitada) return Agenda()
        val atual = horarios ?: try {
            repoAgenda.carregar().also { horarios = it }
        } catch (e: PropostaInseguraException) {
            runCatching { repoAgenda.quarentenar() }
            val segura = Agenda(e.regrasValidas)
            gravarAgenda(segura)
            agendaLegadaEmQuarentena = true
            log("Alteração pendente insegura da agenda foi colocada em quarentena; regras vigentes preservadas.")
            segura
        } catch (_: AgendaInseguraException) {
            runCatching { repoAgenda.quarentenar() }
            val vazia = Agenda()
            gravarAgenda(vazia)
            agendaLegadaEmQuarentena = true
            log("Agenda legada sem janela mínima de 30 min livres a cada 24 h foi colocada em quarentena para evitar travamento permanente.")
            vazia
        } catch (_: Exception) {
            log("Agenda ilegível. Revise os horários.")
            return null
        }
        val vigente = atual.vigente(agora())
        if (vigente !== atual) gravarAgenda(vigente)
        vigente
    }

    fun salvarAgenda(regras: List<Horario>?): Boolean = salvarAgendaDetalhado(regras) == null

    /** Salva ou cancela pendência da agenda. Retorna `null` em sucesso ou mensagem de erro descritiva. */
    fun salvarAgendaDetalhado(regras: List<Horario>?): String? = synchronized(trava) {
        if (!agendaHabilitada) return "Horários indisponíveis nesta versão."
        val atual = agendaDisponivel() ?: return "Agenda ilegível. Revise os horários."
        val nova = if (regras == null) {
            atual.cancelar()
        } else {
            val res = atual.salvarDetalhado(regras, agora(), zona)
            res.agenda ?: return res.erro ?: "Não foi possível salvar os horários."
        }
        if (!gravarAgenda(nova)) return "Não foi possível salvar os horários. Tente novamente."
        agendaLegadaEmQuarentena = false
        null
    }

    val janelaAtiva: Boolean get() = synchronized(trava) {
        val a = agenda()
        a.regras.isNotEmpty() && a.consultar(agora(), zona).first
    }

    val manualAtiva: Boolean get() = synchronized(trava) {
        val atual = sessao ?: return@synchronized corrompida
        val ativa = atual.ativa
        // A guarda do serviço pode observar o fim antes de tick() ou onDestroy().
        if (!ativa && !fimGravado) salvarProgresso()
        ativa
    }

    private fun agora(): Instant = instanteSimulado ?: relogios.rede.obterHoraUtc() ?: relogios.sistema.agoraUtc

    internal fun dominiosPornoExternosAtuais(): Set<String> = dominiosPornoExternos()

    private fun garantirMotorCotas(): MotorCotas {
        motorCotasInterno?.let { return it }
        val motor = MotorCotas(relogios, { zona }, dominiosPornoExternos)
        if (arquivoCotas.exists()) {
            val registro = repoCotas.carregar(lista(), dominiosPornoExternos(), log)
            if (motor.restaurarAposReinicio(registro, lista())) {
                salvarCotasEmDisco(motor)
            }
        }
        motorCotasInterno = motor
        return motor
    }

    private fun salvarCotasEmDisco(motor: MotorCotas): Boolean = try {
        repoCotas.salvar(motor.gerarRegistro(), lista(), dominiosPornoExternos())
        motor.consumirGravacaoPendente()
        true
    } catch (e: Exception) {
        log("Falha ao salvar cotas: ${e.message}")
        false
    }

    /** Drena persistência e expiração pendentes geradas por consultas/operações de cota sob [trava]. */
    private fun drenarPendenciasCotasSobTrava(motor: MotorCotas): Boolean {
        if (motor.consumirGravacaoPendente()) salvarCotasEmDisco(motor)
        return motor.consumirExpiracaoPendente()
    }

    /** Lê sessao.json e cotas.json. sessao.json ilegível ⇒ bloqueio por no máximo 12 h depois da última gravação. */
    fun carregar() = synchronized(trava) {
        try {
            val estado = repoSessao.carregar()
            sessao = estado?.let { Sessao.restaurar(it, relogios) }
            corrompidaAte = null
            ultimaGravacao = relogios.monotonico.agora
            fimGravado = estado != null && estado.ultimoHorarioUtc >= estado.fimUtc
            // Uma segunda leitura offline não pode devolver tempo descontado pela rede.
            if (estado != null && !fimGravado && sessao?.provisoria == false) salvarProgresso()
        } catch (e: SessaoCorrompidaException) {
            val ultima = Instant.ofEpochMilli(arquivoSessao.lastModified())
            corrompidaAte = ultima + LIMITE_SESSAO_CORROMPIDA
            sessao = null
            log("sessao.json ilegível (${e.message}); mantendo o bloqueio até $corrompidaAte (12 h depois da última gravação).")
        }
        if (arquivoCotas.exists()) {
            motorCotasInterno = null
            garantirMotorCotas()
        }
    }

    val corrompida: Boolean get() = synchronized(trava) { corrompidaAte != null && agora() < corrompidaAte!! }

    val bloqueioAtivo: Boolean get() = synchronized(trava) { manualAtiva || janelaAtiva }

    /** Quando o bloqueio acaba (sessão normal ou o teto de 12 h da sessão corrompida). */
    val fimUtc: Instant? get() = synchronized(trava) {
        val fim = if (sessao?.ativa == true) sessao!!.fimUtc else corrompidaAte ?: sessao?.fimUtc
        if (agenda().regras.isEmpty()) return fim
        val (ativa, ate) = agenda().consultar(agora(), zona, fim?.takeIf { manualAtiva })
        if (ativa) ate else fim
    }

    fun horaParaConfirmar(): Instant = agora()

    fun preverFim(inicio: Instant, minutos: Int): Instant = synchronized(trava) {
        fimComAgenda(inicio, inicio.plusSeconds(minutos * 60L))
    }

    private fun fimComAgenda(inicio: Instant, manual: Instant): Instant =
        agenda().consultar(inicio, zona, manual).second ?: manual

    fun usaHoraLocal(): Boolean = relogios.rede.obterHoraUtc() == null

    fun iniciar(duracao: Duration, minutoConfirmado: Long? = null): RespostaIniciar {
        var expirouCota = false
        val resposta = synchronized(trava) {
            if (manualAtiva) return@synchronized RespostaIniciar(false, "ja_ativa")
            val r = Sessao.iniciar(duracao, relogios, limites)
            val nova = r.sessao ?: return@synchronized RespostaIniciar(false, r.motivo!!.paraTexto())
            if (minutoConfirmado != null) {
                val horariosAtuais = agendaDisponivel() ?: return@synchronized RespostaIniciar(false, "agenda_indisponivel")
                val fim = horariosAtuais.consultar(nova.inicioUtc, zona, nova.fimUtc).second ?: nova.fimUtc
                if (Math.floorDiv(fim.epochSecond, 60L) != minutoConfirmado) {
                    return@synchronized RespostaIniciar(false, "fim_confirmado_mudou")
                }
            }
            lista() // Preparar a lista da sessão antes da primeira abertura de app.
            sessao = nova
            fimGravado = false
            corrompidaAte = null
            expirouCota = gravarAgoraSobTrava()
            RespostaIniciar(true, null)
        }
        if (expirouCota) aoExpirarCota?.invoke()
        return resposta
    }

    private fun gravarAgoraSobTrava(): Boolean {
        val s = sessao
        if (s != null) {
            val estado = s.gerarEstado()
            repoSessao.salvar(estado)
            fimGravado = estado.ultimoHorarioUtc >= estado.fimUtc
            ultimaGravacao = relogios.monotonico.agora
        }
        val motor = motorCotasInterno
        if (motor != null && (motor.regras.isNotEmpty() || arquivoCotas.exists())) {
            val res = motor.avancar(bloqueioAtivo, corrompida, telaInterativa = true)
            salvarCotasEmDisco(motor)
            return res.houveExpiracao
        }
        return false
    }

    /** Grava o estado já (usado ao iniciar e em onDestroy/onTaskRemoved). */
    fun gravarAgora() {
        val expirouCota = synchronized(trava) { gravarAgoraSobTrava() }
        if (expirouCota) aoExpirarCota?.invoke()
    }

    private fun salvarProgresso() {
        try {
            val s = sessao ?: return
            val estado = s.gerarEstado()
            repoSessao.salvar(estado)
            fimGravado = estado.ultimoHorarioUtc >= estado.fimUtc
            ultimaGravacao = relogios.monotonico.agora
        } catch (_: java.io.IOException) {
            // Não impedir a liberação. Sem confirmação em disco, a próxima consulta pode repetir.
            log("Falha ao salvar o progresso da sessão.")
        }
    }

    /** Chamado a cada segundo pelo serviço: grava sessão, ressincroniza rede e avança cotas diárias. */
    fun tick(telaInterativa: Boolean = true) {
        var notificarAcessibilidade = false
        var pedirRede = false
        synchronized(trava) {
            val mono = relogios.monotonico.agora
            val s = sessao
            var precisaRedeSessao = false
            if (s != null && manualAtiva) {
                if (s.ativa && (ultimaGravacao == null || mono - ultimaGravacao!! >= intervaloGravacao)) salvarProgresso()
                if (s.ativa && (s.provisoria || s.iniciadaSemRede)) {
                    if (relogios.rede.obterHoraUtc() != null) {
                        val eraSemRede = s.iniciadaSemRede && !s.provisoria
                        s.ressincronizar(relogios)
                        log(if (eraSemRede) "sessão iniciada sem rede: fim refeito com a hora da internet." else "sessão provisória ressincronizada com a hora da internet.")
                        salvarProgresso()
                    } else {
                        precisaRedeSessao = true
                    }
                }
            }
            var precisaRedeCotas = false
            if (motorCotasInterno != null || arquivoCotas.exists()) {
                val motor = garantirMotorCotas()
                val ativoAgora = bloqueioAtivo
                val res = motor.avancar(ativoAgora, corrompida, telaInterativa)
                if (res.precisaGravar) salvarCotasEmDisco(motor)
                if (res.houveExpiracao) notificarAcessibilidade = true
                if (!ativoAgora) {
                    pausouComTelaApagada = false
                } else if (!telaInterativa && res.mudouExcecoes) {
                    pausouComTelaApagada = true
                } else if (telaInterativa && pausouComTelaApagada) {
                    pausouComTelaApagada = false
                    notificarAcessibilidade = true
                }
                if (ativoAgora && motor.precisaHoraRede) {
                    precisaRedeCotas = true
                }
            } else if (!bloqueioAtivo) {
                pausouComTelaApagada = false
            }
            if ((precisaRedeSessao || precisaRedeCotas) &&
                (ultimaTentativaRede == null || mono - ultimaTentativaRede!! >= intervaloRede)
            ) {
                ultimaTentativaRede = mono
                pedirRede = true
            }
        }
        if (pedirRede) atualizarRede?.invoke()
        if (notificarAcessibilidade) aoExpirarCota?.invoke()
    }

    fun tempoRestante(): Duration? = synchronized(trava) {
        if (!bloqueioAtivo) return null
        val manual = if (corrompida) Duration.between(agora(), corrompidaAte!!) else sessao?.tempoRestante
        if (agenda().regras.isEmpty()) return manual
        val inicio = agora()
        val (ativa, ate) = agenda().consultar(inicio, zona, manual?.let { inicio.plus(it) })
        if (ativa) Duration.between(inicio, ate) else manual
    }

    fun adicionarItem(item: ItemLista): String? = synchronized(trava) {
        persistirAlteracao(ServicoLista().adicionar(lista(), item, sessao))
    }

    fun editarLista(alteracao: (ListaBloqueio) -> ListaBloqueio): String? = synchronized(trava) {
        if (bloqueioAtivo) return "Durante a sessão, você pode apenas adicionar itens."
        val atual = lista()
        persistirAlteracao(ServicoLista().salvar(atual, alteracao(atual), sessao))
    }

    private fun persistirAlteracao(resultado: ResultadoLista): String? {
        if (!resultado.aceita) return resultado.mensagem
        return try {
            repoLista.salvar(resultado.lista)
            listaCache = resultado.lista
            listaModificada = arquivoLista.lastModified()
            null
        } catch (_: java.io.IOException) {
            "Não foi possível salvar a lista. Tente novamente."
        }
    }

    /** A lista em vigor: lista.json (relida quando o arquivo muda, para "adicionar vale na hora") ou a padrão. */
    fun lista(): ListaBloqueio = synchronized(trava) {
        val m = if (arquivoLista.exists()) arquivoLista.lastModified() else -2L
        if (listaCache == null || m != listaModificada) {
            listaCache = try { repoLista.carregar() } catch (e: Exception) { log("lista.json ilegível (${e.message}); usando a lista padrão."); null } ?: listaPadrao()
            listaModificada = m
        }
        listaCache!!
    }

    // --- Cotas diárias permitidas ---

    fun cotasResumo(): List<ResumoItemCota> {
        var expirou = false
        val listaResumo = synchronized(trava) {
            if (motorCotasInterno == null && !arquivoCotas.exists()) return@synchronized emptyList()
            val motor = garantirMotorCotas()
            val res = motor.resumo(lista(), bloqueioAtivo, corrompida)
            expirou = drenarPendenciasCotasSobTrava(motor)
            res
        }
        if (expirou) aoExpirarCota?.invoke()
        return listaResumo
    }

    fun salvarCotas(regras: List<RegraCota>): String? {
        var reavaliar = false
        val erro: String? = synchronized(trava) {
            val motor = garantirMotorCotas()
            val tinhaExcecoes = !motor.calcularExcecoes(lista(), bloqueioAtivo, corrompida).vazia
            val res = motor.salvarRegras(regras, lista(), bloqueioAtivo, corrompida)
            if (drenarPendenciasCotasSobTrava(motor)) reavaliar = true
            if (!res.aceita) return@synchronized res.mensagem ?: "Não foi possível salvar as cotas."
            if (!salvarCotasEmDisco(motor)) return@synchronized "Não foi possível salvar as cotas. Tente novamente."
            if (tinhaExcecoes && bloqueioAtivo) reavaliar = true
            null
        }
        if (reavaliar) aoExpirarCota?.invoke()
        return erro
    }

    fun ativarCota(tipo: TipoAlvoCota, alvo: String): String? {
        var expirou = false
        val erro: String? = synchronized(trava) {
            val motor = garantirMotorCotas()
            val res = motor.ativar(tipo, alvo, lista(), bloqueioAtivo, corrompida)
            expirou = drenarPendenciasCotasSobTrava(motor)
            if (!res.aceita) return@synchronized res.mensagem ?: "Não foi possível ativar a cota."
            pausouComTelaApagada = false
            salvarCotasEmDisco(motor)
            null
        }
        if (expirou) aoExpirarCota?.invoke()
        return erro
    }

    fun pausarCota(tipo: TipoAlvoCota, alvo: String): String? {
        var reavaliar = false
        val erro: String? = synchronized(trava) {
            val motor = garantirMotorCotas()
            val res = motor.pausar(tipo, alvo, bloqueioAtivo, corrompida)
            if (drenarPendenciasCotasSobTrava(motor)) reavaliar = true
            if (!res.aceita) return@synchronized res.mensagem ?: "Não foi possível pausar a cota."
            salvarCotasEmDisco(motor)
            reavaliar = true
            null
        }
        if (reavaliar) aoExpirarCota?.invoke()
        return erro
    }

    fun pausarTodasCotas() {
        var expirou = false
        synchronized(trava) {
            pausouComTelaApagada = false
            if (motorCotasInterno == null && !arquivoCotas.exists()) return
            val motor = garantirMotorCotas()
            val pausou = motor.pausarTodas(bloqueioAtivo, corrompida)
            expirou = drenarPendenciasCotasSobTrava(motor)
            if (pausou) salvarCotasEmDisco(motor)
        }
        if (expirou) aoExpirarCota?.invoke()
    }

    fun cotaDisponivelPara(pacote: String?, dominio: String?): ResumoItemCota? {
        var expirou = false
        val item = synchronized(trava) {
            if (motorCotasInterno == null && !arquivoCotas.exists()) return@synchronized null
            val motor = garantirMotorCotas()
            val encontrado = motor.cotaParaAlvo(pacote, dominio, lista(), bloqueioAtivo, corrompida)
            expirou = drenarPendenciasCotasSobTrava(motor)
            encontrado
        }
        if (expirou) aoExpirarCota?.invoke()
        return item
    }

    fun excecoesCotaAtivas(): ExcecoesCotaAtivas {
        var expirou = false
        val excecoes = synchronized(trava) {
            if (motorCotasInterno == null && !arquivoCotas.exists()) return@synchronized ExcecoesCotaAtivas.VAZIA
            val motor = garantirMotorCotas()
            val res = motor.avancar(bloqueioAtivo, corrompida, telaInterativa = true)
            if (res.precisaGravar) salvarCotasEmDisco(motor)
            expirou = res.houveExpiracao
            motor.calcularExcecoes(lista(), bloqueioAtivo, corrompida)
        }
        if (expirou) aoExpirarCota?.invoke()
        return excecoes
    }

    fun resumoNotificacaoCotaAtiva(): String? {
        val ativas = cotasResumo().filter { it.emUso && it.restanteSegundos > 0L }
        if (ativas.isEmpty()) return null
        val menor = ativas.minBy { it.restanteSegundos }.restanteSegundos
        return String.format(java.util.Locale.ROOT, "%02d:%02d", menor / 60L, menor % 60L)
    }
}

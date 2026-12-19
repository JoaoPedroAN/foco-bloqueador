package br.foco.bloqueador.nucleo

import java.io.File
import java.time.Duration
import java.time.Instant
import java.time.ZoneId

data class RespostaIniciar(val aceita: Boolean, val motivo: String?)

/**
 * O "cérebro" do serviço do Android, sem Android: guarda a sessão e a lista em arquivos, grava o estado a cada minuto,
 * trata `sessao.json` ilegível (no máximo 12 h depois da última gravação) e ressincroniza com a hora da rede.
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
) {
    companion object {
        /** Com o sessao.json ilegível, o bloqueio dura no máximo isto depois da última gravação do arquivo. */
        val LIMITE_SESSAO_CORROMPIDA: Duration = Duration.ofHours(12)
    }

    @Volatile internal var instanteSimulado: Instant? = null
    private val repoAgenda = RepositorioAgenda(File(pasta, "agenda.json"))
    private var horarios: Agenda? = null
    private val zona get() = ZoneId.systemDefault()

    private fun gravarAgenda(nova: Agenda): Boolean = try {
        repoAgenda.salvar(nova)
        horarios = nova
        true
    } catch (_: java.io.IOException) {
        log("Falha ao salvar agenda.")
        false
    }

    fun agenda(): Agenda = agendaDisponivel() ?: Agenda()

    /** Sem leitura confiável, não substituir o arquivo nem cancelar verificações. */
    internal fun agendaDisponivel(): Agenda? = synchronized(trava) {
        if (!agendaHabilitada) return Agenda()
        val atual = horarios ?: try {
            repoAgenda.carregar().also { horarios = it }
        } catch (_: Exception) {
            log("Agenda ilegível. Revise os horários.")
            return null
        }
        val vigente = atual.vigente(agora())
        if (vigente !== atual) gravarAgenda(vigente)
        vigente
    }

    fun salvarAgenda(regras: List<Horario>?): Boolean = synchronized(trava) {
        if (!agendaHabilitada) return false
        val atual = agendaDisponivel() ?: return false
        val nova = if (regras == null) atual.cancelar() else atual.salvar(regras, agora(), zona) ?: return false
        gravarAgenda(nova)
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

    private val arquivoSessao = File(pasta, "sessao.json")
    private val arquivoLista = File(pasta, "lista.json")
    private val repoSessao = RepositorioSessao(arquivoSessao)
    private val repoLista = RepositorioLista(arquivoLista)
    private val trava = Any()

    var sessao: Sessao? = null
        private set
    private var corrompidaAte: Instant? = null
    private var ultimaGravacao: Duration? = null
    private var fimGravado = false
    private var ultimaTentativaRede: Duration? = null
    private var listaCache: ListaBloqueio? = null
    private var listaModificada = -1L

    private fun agora(): Instant = instanteSimulado ?: relogios.rede.obterHoraUtc() ?: relogios.sistema.agoraUtc

    /** Lê sessao.json. Ilegível ⇒ bloqueio por no máximo 12 h depois da última gravação (nunca vira "sem sessão"). */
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

    fun iniciar(duracao: Duration, minutoConfirmado: Long? = null): RespostaIniciar = synchronized(trava) {
        if (manualAtiva) return RespostaIniciar(false, "ja_ativa")
        val r = Sessao.iniciar(duracao, relogios, limites)
        val nova = r.sessao ?: return RespostaIniciar(false, r.motivo!!.paraTexto())
        if (minutoConfirmado != null) {
            val horariosAtuais = agendaDisponivel() ?: return RespostaIniciar(false, "agenda_indisponivel")
            val fim = horariosAtuais.consultar(nova.inicioUtc, zona, nova.fimUtc).second ?: nova.fimUtc
            if (Math.floorDiv(fim.epochSecond, 60L) != minutoConfirmado) {
                return RespostaIniciar(false, "fim_confirmado_mudou")
            }
        }
        lista() // Preparar a lista da sessão antes da primeira abertura de app.
        sessao = nova
        fimGravado = false
        corrompidaAte = null
        gravarAgora()
        RespostaIniciar(true, null)
    }

    /** Grava o estado já (usado ao iniciar e em onDestroy/onTaskRemoved). */
    fun gravarAgora() = synchronized(trava) {
        val s = sessao ?: return
        val estado = s.gerarEstado()
        repoSessao.salvar(estado)
        fimGravado = estado.ultimoHorarioUtc >= estado.fimUtc
        ultimaGravacao = relogios.monotonico.agora
    }

    private fun salvarProgresso() {
        try {
            gravarAgora()
        } catch (_: java.io.IOException) {
            // Não impedir a liberação. Sem confirmação em disco, a próxima consulta pode repetir.
            log("Falha ao salvar o progresso da sessão.")
        }
    }

    /** Chamado a cada segundo pelo serviço: grava a cada minuto e ressincroniza com a rede. */
    fun tick() = synchronized(trava) {
        val s = sessao ?: return
        if (!manualAtiva) return
        val mono = relogios.monotonico.agora
        if (s.ativa && (ultimaGravacao == null || mono - ultimaGravacao!! >= intervaloGravacao)) gravarAgora()
        if (s.ativa && (s.provisoria || s.iniciadaSemRede)) {
            if (relogios.rede.obterHoraUtc() != null) {
                val eraSemRede = s.iniciadaSemRede && !s.provisoria
                s.ressincronizar(relogios)
                log(if (eraSemRede) "sessão iniciada sem rede: fim refeito com a hora da internet." else "sessão provisória ressincronizada com a hora da internet.")
                salvarProgresso()
            } else if (ultimaTentativaRede == null || mono - ultimaTentativaRede!! >= intervaloRede) {
                ultimaTentativaRede = mono
                atualizarRede?.invoke()
            }
        }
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
}

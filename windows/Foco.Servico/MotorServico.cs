using Foco.Nucleo;
using Foco.Nucleo.Cotas;
using Foco.Nucleo.Dns;
using Foco.Servico.Dns;

namespace Foco.Servico;

public sealed record StatusServico(bool Ativa, double RestanteSegundos, DateTimeOffset? FimUtc, bool Provisoria, bool Corrompida, bool SoAgenda = false, DateTimeOffset? Proxima = null, AvisoBloqueioApp? UltimoBloqueioApp = null, bool DnsIncompleto = false, string Pendencias = "", bool AgendaPendente = false);
public sealed record RespostaIniciar(bool Aceita, string? Motivo, StatusServico Status);

/// <summary>
/// O cérebro do serviço (W05), sem nada de Windows em si: guarda a sessão e a lista em arquivos, aplica/remove o bloco do hosts
/// e confere tudo a cada <see cref="Tick"/> (o serviço chama a cada 5 s). Nenhuma operação encerra a sessão: ela só acaba com o tempo.
/// </summary>
public sealed class MotorServico
{
    /// <summary>Com o sessao.json ilegível, o bloqueio dura no máximo isto depois da última gravação do arquivo.</summary>
    public static readonly TimeSpan LimiteSessaoCorrompida = TimeSpan.FromHours(12);

    // Escritas adquirem ciclo e depois estado. Leituras nunca esperam E/S das placas.
    private readonly object _ciclo = new();
    private readonly object _trava = new();
    private readonly string _pasta;
    private readonly AplicadorHosts _hosts;
    private readonly Relogios _rel;
    private readonly Limites _limites;
    private readonly Func<ListaBloqueio> _listaPadrao;
    private readonly Action<string> _log;
    private readonly Action? _atualizarRede;
    private readonly MonitorProcessos? _monitorProcessos;
    private readonly AplicadorPoliticas? _politicas;
    private readonly AplicadorEndurecimento? _endurecimento;
    private readonly IServidorDnsLocal? _servidorDns;
    private readonly AplicadorDnsRede? _dnsRede;
    private readonly Func<bool>? _podeUsarDnsLocal;
    private readonly AtualizadorListasExternas? _atualizadorListas;
    private readonly RepositorioSessao _repoSessao;
    private readonly RepositorioLista _repoLista;
    private readonly ServicoLista _servicoLista = new();

    private readonly AgendaServico _agenda;
    private readonly CotasServico _cotas;
    private bool _carregada;
    private Sessao? _sessao;
    private DateTimeOffset? _corrompidaAte;
    private ListaBloqueio? _lista;
    private IReadOnlySet<string>? _dominiosPorno;
    private bool _fimRegistrado;
    private bool _saldoPendente;
    private volatile bool _limpeza;
    private TimeSpan _limiteMono;
    private AvisoBloqueioApp? _ultimoBloqueioApp;
    private long _seqBloqueioApp;
    private readonly HashSet<(int Pid, DateTimeOffset InicioUtc)> _editoresLogados = [];

    public MotorServico(string pastaDados, AplicadorHosts hosts, Relogios relogios, Limites limites,
        Func<ListaBloqueio> listaPadrao, Action<string> log, Action? atualizarRede = null, MonitorProcessos? monitorProcessos = null,
        AplicadorPoliticas? politicas = null, AplicadorEndurecimento? endurecimento = null,
        IServidorDnsLocal? servidorDns = null, AplicadorDnsRede? dnsRede = null, AtualizadorListasExternas? atualizadorListas = null,
        Func<bool>? podeUsarDnsLocal = null, Func<TimeZoneInfo>? fusoCotas = null)
    {
        (_pasta, _hosts, _rel, _limites, _listaPadrao, _log, _atualizarRede, _monitorProcessos, _politicas, _endurecimento, _servidorDns, _dnsRede, _atualizadorListas) =
            (pastaDados, hosts, relogios, limites, listaPadrao, log, atualizarRede, monitorProcessos, politicas, endurecimento, servidorDns, dnsRede, atualizadorListas);
        _podeUsarDnsLocal = podeUsarDnsLocal;
        _agenda = new(pastaDados, relogios, log, () => !SessaoAtiva() && _hosts.EstaAplicado() || _dnsRede?.TemPendenciasDeLimpeza() == true);
        _cotas = new(pastaDados, relogios, log, fusoCotas);
        _repoSessao = new RepositorioSessao(CaminhoSessao);
        _repoLista = new RepositorioLista(Path.Combine(pastaDados, "lista.json"));
    }

    private string CaminhoSessao => Path.Combine(_pasta, "sessao.json");
    private DateTimeOffset Agora() => _rel.Rede.ObterHoraUtc() ?? _rel.Sistema.AgoraUtc;

    /// <summary>
    /// Lê o sessao.json uma vez. Só marca como carregado depois de ler com sucesso, de não haver arquivo ou de ele estar corrompido.
    /// Qualquer outro erro (arquivo travado por antivírus/backup, sem permissão) sobe e o próximo ciclo tenta de novo:
    /// nunca se dá a sessão por inexistente sem ter lido (isso soltaria o bloqueio).
    /// </summary>
    private void Carregar()
    {
        if (_carregada) return;
        try
        {
            var estado = ComRetentativa("ler sessão", _repoSessao.Carregar);
            if (estado is not null)
            {
                _fimRegistrado = estado.UltimoHorarioUtc == estado.FimUtc;
                _limpeza = !_fimRegistrado || _hosts.EstaAplicado();
                _sessao = Sessao.Restaurar(estado, _rel);
                _log($"sessao.json restaurado: faltam {_sessao.TempoRestante:hh\\:mm\\:ss}{(_sessao.Provisoria ? " (provisória, sem hora da rede)" : "")}.");
            }
            _carregada = true;
        }
        catch (SessaoCorrompidaException e)
        {
            var ultima = new DateTimeOffset(File.GetLastWriteTimeUtc(CaminhoSessao), TimeSpan.Zero);
            var agora = Agora();
            _corrompidaAte = (ultima > agora ? agora : ultima) + LimiteSessaoCorrompida;
            _limiteMono = _rel.Monotonico.Agora + (_corrompidaAte.Value - agora);
            _carregada = true;
            _log($"sessao.json ilegível ({e.Message}); mantendo o bloqueio até {_corrompidaAte:u} (limite de 12 h).");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log($"sessao.json não pôde ser lido agora ({e.GetType().Name}); o bloqueio atual fica como está e o próximo ciclo tenta de novo.");
            throw;
        }
    }

    private bool CorrompidaAtiva()
    {
        if (_corrompidaAte is null) return false;
        return SaldoCorrompido() > TimeSpan.Zero;
    }

    private TimeSpan SaldoCorrompido() => TimeSpan.FromTicks(Math.Min(
        (_corrompidaAte!.Value - Agora()).Ticks, (_limiteMono - _rel.Monotonico.Agora).Ticks));

    private bool SessaoAtiva() => _sessao is { Ativa: true };
    private bool BloqueioAtivo() => SessaoAtiva() || CorrompidaAtiva() || JanelaAtiva();

    private bool JanelaAtiva()
    {
        var r = _agenda.Ler();
        return r.Agenda.Consultar(r.UltimaHora, TimeZoneInfo.Local).Ativa;
    }

    public Agenda LerAgenda() { lock (_trava) return _agenda.Ler().Agenda; }

    // ---- cotas ----
    public ResumoCotas LerCotas()
    {
        ResumoCotas resumo;
        bool reaplicar;
        lock (_trava)
        {
            Carregar();
            var ativa = BloqueioAtivo();
            resumo = _cotas.LerResumo(ativa, CorrompidaAtiva(), ListaAtual(), DominiosPornoAtuais());
            reaplicar = ativa && _cotas.PrecisaReaplicarRede;
        }
        if (reaplicar)
        {
            lock (_ciclo)
            {
                bool aindaAtiva;
                lock (_trava) aindaAtiva = BloqueioAtivo() && _cotas.PrecisaReaplicarRede;
                if (aindaAtiva) AplicarBloqueiosRede();
            }
        }
        return resumo;
    }

    public ResultadoOperacaoCota SalvarCotas(IReadOnlyList<RegraCota> regras)
    {
        lock (_ciclo)
        {
            ResultadoOperacaoCota res;
            bool reaplicar;
            lock (_trava)
            {
                Carregar();
                var ativa = BloqueioAtivo();
                res = _cotas.SalvarRegras(regras, ativa, ListaAtual(), DominiosPornoAtuais());
                reaplicar = res.Ok && ativa;
            }
            if (reaplicar) AplicarBloqueiosRede();
            return res;
        }
    }

    public ResultadoOperacaoCota AtivarCota(TipoAlvoCota tipo, string alvo)
    {
        lock (_ciclo)
        {
            ResultadoOperacaoCota res;
            bool reaplicar;
            lock (_trava)
            {
                Carregar();
                var ativa = BloqueioAtivo();
                res = _cotas.Ativar(tipo, alvo, ativa, CorrompidaAtiva(), ListaAtual(), DominiosPornoAtuais());
                reaplicar = res.Ok && ativa;
            }
            if (reaplicar) AplicarBloqueiosRede();
            return res;
        }
    }

    public ResultadoOperacaoCota PausarCota(TipoAlvoCota tipo, string alvo)
    {
        lock (_ciclo)
        {
            ResultadoOperacaoCota res;
            bool reaplicar;
            lock (_trava)
            {
                Carregar();
                var ativa = BloqueioAtivo();
                res = _cotas.Pausar(tipo, alvo, ativa, ListaAtual(), DominiosPornoAtuais());
                reaplicar = res.Ok && ativa;
            }
            if (reaplicar) AplicarBloqueiosRede();
            return res;
        }
    }

    /// <summary>Avança a contabilização monotônica das cotas (chamado a cada 1 s) e rebloqueia de imediato ao expirar.</summary>
    public void AvancarCotas()
    {
        bool precisaReaplicar;
        lock (_trava)
        {
            Carregar();
            var ativa = BloqueioAtivo();
            var res = _cotas.Avancar(ativa, ListaAtual(), DominiosPornoAtuais());
            precisaReaplicar = ativa && (res.MudouEstado || res.AlgumaExpirou || _cotas.PrecisaReaplicarRede);
        }
        if (precisaReaplicar)
        {
            lock (_ciclo)
            {
                bool aindaAtiva;
                lock (_trava) aindaAtiva = BloqueioAtivo();
                if (aindaAtiva) AplicarBloqueiosRede();
            }
        }
    }

    public void GravarCotasAoParar()
    {
        lock (_trava)
        {
            if (!_carregada) return;
            _cotas.GravarCheckpointSeNecessario(ListaAtual(), DominiosPornoAtuais());
        }
    }

    private static string[] CalcularDominiosEfetivos(
        ListaBloqueio lista,
        IReadOnlySet<string> dominiosPorno,
        ExcecoesCotaAtivas excecoes) =>
        lista.ItensAtivos()
            .Where(i => i.Tipo == TipoItem.Dominio)
            .Select(i => i.Valor)
            .Where(d => ClassificadorPornografia.EhDominioPornografia(d, dominiosPorno) || !excecoes.PermiteDominio(d, dominiosPorno))
            .ToArray();

    public string[] DominiosEfetivamenteBloqueados()
    {
        lock (_trava)
        {
            Carregar();
            if (!BloqueioAtivo()) return [];
            var lista = ListaAtual();
            var externa = DominiosPornoAtuais();
            var excecoes = _cotas.CalcularExcecoes(true, CorrompidaAtiva(), lista, externa);
            return CalcularDominiosEfetivos(lista, externa, excecoes);
        }
    }

    public string[] ProcessosEfetivamenteBloqueados()
    {
        lock (_trava)
        {
            Carregar();
            if (!BloqueioAtivo()) return [];
            var lista = ListaAtual();
            var externa = DominiosPornoAtuais();
            var excecoes = _cotas.CalcularExcecoes(true, CorrompidaAtiva(), lista, externa);
            return lista.ItensAtivos()
                .Where(i => i.Tipo == TipoItem.ProcessoWindows)
                .Select(i => i.Valor)
                .Where(p => ClassificadorPornografia.EhAppPornografia(p) || !excecoes.PermiteProcesso(p))
                .ToArray();
        }
    }

    public string? AlterarAgenda(Horario[]? horarios)
    {
        if (_rel.Rede.ObterHoraUtc() is null) _atualizarRede?.Invoke();
        lock (_ciclo)
        {
            string? erro;
            bool aplicar;
            lock (_trava)
            {
                Carregar();
                if ((_limpeza && !BloqueioAtivo()) || _saldoPendente || _agenda.GravacaoPendente)
                    return "Aguarde a limpeza antes de alterar os horários.";
                erro = _agenda.Alterar(horarios);
                aplicar = erro == null && BloqueioAtivo();
            }
            if (aplicar) AplicarBloqueiosRede();
            return erro;
        }
    }

    private StatusServico MontarStatus()
    {
        var incompleto = _dnsIncompleto || _servidorDns is { EstaAtivo: true, FalhaEncaminhamento: true };
        var r = _agenda.Ler();
        var avisos = new List<string>();
        if (incompleto) avisos.Add("DNS/firewall");
        if (_pendencias.Length > 0) avisos.Add(_pendencias);
        if (_agenda.GravacaoPendente) avisos.Add("gravação da agenda");
        if (_limpeza && !BloqueioAtivo()) avisos.Add("limpeza em andamento");
        if (_saldoPendente) avisos.Add("gravação da sessão");
        var pendencias = string.Join(", ", avisos);
        if (_avisoApp.Length > 0 && BloqueioAtivo()) pendencias += " " + _avisoApp;
        var manual = SessaoAtiva() ? _sessao!.TempoRestante : CorrompidaAtiva() ? SaldoCorrompido() : TimeSpan.Zero;
        var situacao = r.Agenda.Consultar(r.UltimaHora, TimeZoneInfo.Local, manual);
        // A redução pode entrar em vigor antes da próxima janela e eliminá-la.
        var espera = r.Agenda.Pendente != null;
        if (situacao.Ativa && r.Agenda.Horarios.Length > 0)
            return new(true, (situacao.Fim - r.UltimaHora)?.TotalSeconds ?? 0, situacao.Fim?.ToUniversalTime(),
                _sessao?.Provisoria == true, CorrompidaAtiva(), manual == TimeSpan.Zero, situacao.Proxima, _ultimoBloqueioApp, incompleto, pendencias, espera);
        if (SessaoAtiva())
            return new(true, _sessao!.TempoRestante.TotalSeconds, _sessao.FimUtc, _sessao.Provisoria, false, false, null, _ultimoBloqueioApp, incompleto, pendencias, espera);
        if (CorrompidaAtiva())
            return new(true, SaldoCorrompido().TotalSeconds, _corrompidaAte, false, true, false, null, _ultimoBloqueioApp, incompleto, pendencias, espera);
        return new(false, 0, _sessao?.FimUtc, false, false, false, situacao.Proxima, _ultimoBloqueioApp, incompleto, pendencias, espera);
    }

    public StatusServico Status()
    {
        lock (_trava)
        {
            try { Carregar(); return MontarStatus(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return new(false, 0, null, true, false, DnsIncompleto: _dnsIncompleto,
                    Pendencias: _carregada ? "leitura da agenda" : "leitura da sessão");
            }
        }
    }

    public RespostaIniciar IniciarSessao(TimeSpan duracao)
    {
        _atualizarRede?.Invoke(); // tenta ter a hora da rede antes de começar (fora da trava: pode demorar)
        lock (_ciclo)
        {
            lock (_trava)
            {
                Carregar();
                if (SessaoAtiva() || CorrompidaAtiva()) return new(false, "ja_ativa", MontarStatus());
                var anterior = MontarStatus();
                if (anterior.Pendencias.Length > 0)
                    return new(false, "recuperacao_pendente", anterior);
                RegistrarFimSePreciso();
                var r = Sessao.Iniciar(duracao, _rel, _limites);
                if (!r.Aceita) return new(false, r.Motivo!.Value.ParaTexto(), MontarStatus());
                if (_corrompidaAte is not null || File.Exists(CaminhoSessao) && SessaoCorrompidaNoDisco())
                {
                    File.Move(CaminhoSessao, CaminhoSessao + ".corrompido", overwrite: true); // guarda o arquivo ruim, não apaga
                    _corrompidaAte = null;
                }
                GravarSessao(r.Sessao!);
                _sessao = r.Sessao;
                _fimRegistrado = false;
                _log($"sessão iniciada: {duracao:hh\\:mm\\:ss}{(r.Sessao!.IniciadaSemRede ? " (sem hora da rede)" : "")}.");
            }
            AplicarBloqueiosRede();
            lock (_trava) return new(true, null, MontarStatus());
        }
    }

    private void RegistrarFimSePreciso()
    {
        if (_sessao is { Ativa: false } && !_fimRegistrado) { _fimRegistrado = true; _log("sessão manual terminou."); }
    }

    private bool SessaoCorrompidaNoDisco()
    {
        try { _repoSessao.Carregar(); return false; } catch (SessaoCorrompidaException) { return true; }
    }

    // ---- lista ----
    public ListaBloqueio LerLista() { lock (_trava) return ListaAtual(); }

    private ListaBloqueio ListaAtual()
    {
        if (_lista is not null) return _lista;
        try { _lista = _repoLista.Carregar() ?? _listaPadrao(); }
        catch (ListaCorrompidaException e)
        {
            var c = _repoLista.Caminho;
            try { File.Move(c, c + ".corrompida", overwrite: true); } catch (IOException) { /* já movido */ }
            _log($"lista.json ilegível ({e.Message}); usando a lista padrão e guardando o arquivo ruim em lista.json.corrompida.");
            _lista = _listaPadrao();
        }
        return _lista;
    }

    public ResultadoLista AdicionarALista(ItemLista item)
    {
        lock (_ciclo)
        {
            ResultadoLista r;
            bool aplicar;
            lock (_trava)
            {
                Carregar();
                r = _servicoLista.Adicionar(ListaAtual(), item, _sessao);
                if (!r.Aceita) return r;
                ComRetentativa("gravar lista", () => { _repoLista.Salvar(r.Lista); return true; });
                _lista = r.Lista;
                aplicar = BloqueioAtivo();
            }
            if (aplicar) AplicarBloqueiosRede();
            return r;
        }
    }

    public ResultadoLista SalvarLista(ListaBloqueio nova)
    {
        lock (_ciclo)
        {
            ResultadoLista r;
            bool aplicar;
            lock (_trava)
            {
                Carregar();
                var atual = ListaAtual();
                if (nova.Grupos.Count == 0) return new(false, atual, "Inclua pelo menos um grupo.", []);
                r = _servicoLista.Salvar(atual, nova, _sessao);
                if (r.Aceita && (CorrompidaAtiva() || JanelaAtiva()) && !SessaoAtiva())
                {
                    var perdidos = atual.ItensAtivos().Except(nova.ItensAtivos()).ToList();
                    if (perdidos.Count > 0) r = new(false, atual, "Remoção travada durante o bloqueio.", perdidos);
                }
                if (!r.Aceita) return r;
                ComRetentativa("gravar lista", () => { _repoLista.Salvar(r.Lista); return true; });
                _lista = r.Lista;
                aplicar = BloqueioAtivo();
            }
            if (aplicar) AplicarBloqueiosRede();
            return r;
        }
    }

    private IReadOnlySet<string> DominiosPornoAtuais() =>
        _dominiosPorno ??= _atualizadorListas?.CarregarConjuntoAtual() ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private readonly SemaphoreSlim _travaAtualizacaoListas = new(1, 1);

    public ResultadoAtualizacaoLista AtualizarListas()
    {
        if (!_travaAtualizacaoListas.Wait(0))
            return new(false, 0, null, "Já há uma atualização de listas em andamento.");

        try
        {
            lock (_trava)
            {
                Carregar();
                if (BloqueioAtivo())
                    return new(false, 0, null, "Atualização de listas travada durante o bloqueio.");
                if (_atualizadorListas is null)
                    return new(false, 0, null, "Atualizador de listas não configurado.");
            }

            var preparada = _atualizadorListas.PrepararAsync().GetAwaiter().GetResult();
            if (!preparada.Resultado.Sucesso) return preparada.Resultado;

            lock (_ciclo)
            lock (_trava)
            {
                Carregar();
                if (BloqueioAtivo())
                    return new(false, 0, null, "Atualização de listas travada durante o bloqueio.");

                var resultado = _atualizadorListas.Publicar(preparada);
                _dominiosPorno = _atualizadorListas.CarregarConjuntoAtual();
                return resultado;
            }
        }
        finally
        {
            _travaAtualizacaoListas.Release();
        }
    }
    // ---- ciclo ----
    private void GravarSessao(Sessao sessao) => ComRetentativa("gravar sessão", () =>
    {
        _repoSessao.Salvar(sessao.GerarEstado());
        return true;
    });

    private T ComRetentativa<T>(string etapa, Func<T> operar) => ComRetentativa(etapa, operar, _log);

    internal static T ComRetentativa<T>(string etapa, Func<T> operar, Action<string> log)
    {
        var tempo = System.Diagnostics.Stopwatch.StartNew();
        for (int tentativa = 0; ; tentativa++)
        {
            try { return operar(); }
            catch (IOException e) when (tentativa < 3 && (e.HResult & 0xffff) is 32 or 33)
            {
                log($"{etapa} em uso após {tempo.ElapsedMilliseconds} ms. Retentativa {tentativa + 1}/3.");
                Thread.Sleep(50 << tentativa);
            }
        }
    }

    private void AplicarBloqueiosRede()
    {
        _limpeza = true;
        ListaBloqueio lista;
        IReadOnlySet<string> externa;
        ExcecoesCotaAtivas excecoes;
        string[] dominios;
        lock (_trava)
        {
            lista = ListaAtual();
            externa = DominiosPornoAtuais();
            excecoes = _cotas.CalcularExcecoes(BloqueioAtivo(), CorrompidaAtiva(), lista, externa);
            dominios = CalcularDominiosEfetivos(lista, externa, excecoes);
            _cotas.LimparReaplicacaoRedePendente();
        }
        try { ComRetentativa("aplicar hosts", () => _hosts.Aplicar(dominios)); if (_pendencias == "hosts") _pendencias = ""; }
        catch (Exception e) { _pendencias = "hosts"; _log($"falha ao aplicar hosts: {e.Message}"); }

        if (_servidorDns is not null && _podeUsarDnsLocal?.Invoke() == false)
        {
            _dnsIncompleto = true;
            RestaurarDnsDepoisDaSessao();
        }
        else if (_servidorDns is not null)
        {
            if (!ReferenceEquals(lista, _listaDnsAplicada)
                || !ReferenceEquals(externa, _listaExternaAplicada)
                || !excecoes.Equivalente(_excecoesCotaAplicadas))
            {
                _servidorDns.AtualizarRegras(new RegrasFiltroDns(lista, externa, _listaPadrao(), excecoes));
                _listaDnsAplicada = lista;
                _listaExternaAplicada = externa;
                _excecoesCotaAplicadas = excecoes;
            }
            var dnsOk = _servidorDns.EstaAtivo;
            if (!dnsOk)
            {
                try
                {
                    _servidorDns.GarantirIniciado();
                    dnsOk = _servidorDns.EstaAtivo;
                }
                catch (Exception e)
                {
                    _log($"falha ao iniciar servidor DNS local: {e.Message}");
                    dnsOk = false;
                }
            }

            var util = dnsOk && (_dnsRede is null || _servidorDns.VerificarResolucao());
            if (util)
            {
                _resolucaoVerificada = true;
                _falhasResolucao = 0;
            }
            else if (!dnsOk || !_resolucaoVerificada || ++_falhasResolucao >= 2)
            {
                dnsOk = false;
                _resolucaoVerificada = false;
            }
            _dnsIncompleto = !util;
            if (dnsOk)
            {
                if (_dnsRede is not null)
                {
                    try { if (util) _dnsIncompleto = _dnsRede.Aplicar().Erros != 0; }
                    catch (Exception e)
                    {
                        _dnsIncompleto = true;
                        _log($"falha ao aplicar DNS/firewall de rede: {e.Message}");
                    }
                }
            }
            else if (_dnsRede is not null)
            {
                try
                {
                    if (_dnsRede.Reverter().Erros != 0)
                        _log("recuperação DNS/firewall pendente após falha do resolvedor. Nova tentativa no próximo ciclo.");
                    else _log("falha segura (R4): DNS original e firewall restaurados porque o filtro DNS local está indisponível.");
                }
                catch (Exception e) { _log($"falha ao reverter DNS/firewall em falha segura: {e.Message}"); }
            }
        }
        else if (_dnsRede is not null)
        {
            // Sem servidor DNS ativo configurado, garante que não fiquem resíduos em placas/firewall
            try { _dnsRede.Reverter(); }
            catch (Exception e) { _log($"falha ao limpar DNS/firewall sem servidor DNS: {e.Message}"); }
        }

        if (_endurecimento is { PermitidoNoMotor: true })
        {
            try { _endurecimento.Aplicar(); }
            catch (Exception e) { _log($"falha ao aplicar endurecimento: {e.Message}"); }
        }
    }

    private volatile string _pendencias = "";
    private volatile string _avisoApp = "";
    private bool _resolucaoVerificada;
    private int _falhasResolucao;
    private volatile bool _dnsIncompleto;
    private ListaBloqueio? _listaDnsAplicada;
    private IReadOnlySet<string>? _listaExternaAplicada;
    private ExcecoesCotaAtivas? _excecoesCotaAplicadas;

    private static readonly RegrasFiltroDns DnsSemBloqueio = new(new ListaBloqueio(), null);

    private bool RestaurarDnsDepoisDaSessao()
    {
        _resolucaoVerificada = false;
        _falhasResolucao = 0;
        var restaurado = false;
        try
        {
            _servidorDns?.AtualizarRegras(DnsSemBloqueio);
            _listaDnsAplicada = null;
            _listaExternaAplicada = null;
            _excecoesCotaAplicadas = null;
            try
            {
                restaurado = _dnsRede?.Reverter().Erros is null or 0;
            }
            catch (Exception e)
            {
                _log($"restauração DNS pendente: {e.Message}");
            }
            if (restaurado)
                _servidorDns?.Parar();
            else
                _servidorDns?.GarantirIniciado();
        }
        catch (Exception e)
        {
            restaurado = false;
            _log($"falha no ciclo de restauração DNS/firewall: {e.Message}");
        }
        return restaurado;
    }

    /// <summary>Uma volta de conferência (a cada 5 s): restaura/ressincroniza a sessão, reaplica ou remove o hosts, grava o estado.</summary>
    public void Tick()
    {
        try { Reconciliar(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentOutOfRangeException)
        {
            // Estado incerto: manter hosts e os originais. Não deixar uma placa
            // apontando para um processo que não conseguiu iniciar o filtro.
            lock (_ciclo)
            {
                if (_servidorDns is not null && !_servidorDns.EstaAtivo)
                {
                    _dnsIncompleto = true;
                    RestaurarDnsDepoisDaSessao();
                }
            }
            throw;
        }
    }

    private void Reconciliar()
    {
        bool precisaRede;
        lock (_trava)
        {
            Carregar();
            precisaRede = (_agenda.Ler().Agenda.Horarios.Length > 0 && _rel.Rede.ObterHoraUtc() is null)
                || _sessao is { Provisoria: true } or { IniciadaSemRede: true }
                || _cotas.PrecisaHoraRede(ListaAtual(), DominiosPornoAtuais());
        }
        if (precisaRede) _atualizarRede?.Invoke();
        lock (_ciclo)
        {
            bool aplicar;
            lock (_trava)
            {
                _agenda.Ler(ciclo: true);
                if (_sessao is not null)
                {
                    var estavaProvisoria = _sessao.Provisoria;
                    var estavaSemRede = _sessao.IniciadaSemRede;
                    _sessao.Ressincronizar(_rel);
                    _sessao.ReancorarFim(_rel);
                    if (estavaProvisoria && !_sessao.Provisoria) _log("sessão ressincronizada com a hora da rede.");
                    if (estavaSemRede && !_sessao.IniciadaSemRede) _log($"fim da sessão refeito com a hora da rede: {_sessao.FimUtc:u}.");
                }
                if (_corrompidaAte is not null && !CorrompidaAtiva() && !SessaoAtiva())
                {
                    _log("prazo de 12 h do sessao.json ilegível acabou: bloqueio liberado.");
                    File.Move(CaminhoSessao, CaminhoSessao + ".corrompido", true);
                    _corrompidaAte = null;
                }
                aplicar = BloqueioAtivo();
                var listaAtual = ListaAtual();
                var pornoAtual = DominiosPornoAtuais();
                if (!aplicar) _cotas.PausarTodas(listaAtual, pornoAtual);
                _cotas.Avancar(aplicar, listaAtual, pornoAtual);
            }

            if (aplicar) AplicarBloqueiosRede();
            else
            {
                var hostsRestaurado = false;
                try { ComRetentativa("remover hosts", _hosts.Remover); hostsRestaurado = true; }
                catch (Exception e) { _log($"falha ao remover bloco do hosts: {e.Message}"); }
                var dnsRestaurado = RestaurarDnsDepoisDaSessao();
                _dnsIncompleto = !dnsRestaurado;
                var politicasOk = false;
                try { politicasOk = _politicas?.Reverter().Erros is null or 0 && _politicas?.RecuperacaoPendente != true; }
                catch (Exception e) { _log($"falha ao reverter políticas de navegador: {e.Message}"); }
                var permissoesOk = false;
                try { permissoesOk = _endurecimento?.Reverter(podeRemoverTarefaVigia: dnsRestaurado && hostsRestaurado && politicasOk).Erros is null or 0; }
                catch (Exception e) { _log($"falha ao reverter endurecimento: {e.Message}"); }
                var falhas = new List<string>();
                if (!hostsRestaurado) falhas.Add("hosts");
                if (!politicasOk) falhas.Add("políticas do navegador");
                if (!permissoesOk) falhas.Add("permissões");
                _pendencias = string.Join(", ", falhas);
                _avisoApp = "";
            }

            // Mesmo que a gravação falhe, a rede já recebeu a tentativa de limpeza.
            lock (_trava)
            {
                if (_sessao != null && !_fimRegistrado)
                {
                    _saldoPendente = true;
                    var estado = _sessao.GerarEstado();
                    ComRetentativa("gravar sessão", () => { _repoSessao.Salvar(estado); return true; });
                    _saldoPendente = false;
                    if (estado.UltimoHorarioUtc == estado.FimUtc) RegistrarFimSePreciso();
                }
                if (!aplicar) _limpeza = false;
            }
        }
    }

    /// <summary>Monitora e encerra processos da lista durante o bloqueio ativo (chamado a cada 1 s).</summary>
    public void MonitorarProcessos()
    {
        if (_monitorProcessos is null) return;

        ContextoBloqueio LerContexto()
        {
            lock (_trava)
            {
                Carregar();
                var st = MontarStatus();
                if (!st.Ativa && _editoresLogados.Count > 0) _editoresLogados.Clear();
                var lista = ListaAtual();
                var excecoes = st.Ativa
                    ? _cotas.CalcularExcecoes(true, st.Corrompida, lista, DominiosPornoAtuais())
                    : ExcecoesCotaAtivas.Vazia;
                return new ContextoBloqueio(st.Ativa, st.FimUtc, lista, excecoes);
            }
        }

        var decisoes = _monitorProcessos.Verificar(LerContexto, (app, fimUtc) =>
        {
            lock (_trava)
            {
                _ultimoBloqueioApp = new AvisoBloqueioApp(++_seqBloqueioApp, app, fimUtc, Agora());
            }
        });

        foreach (var d in decisoes)
        {
            if (d.Acao is AcaoProcesso.EncerradoSuave or AcaoProcesso.EncerradoForcado)
            {
                _log($"{d.Processo.NomeExe} encerrado ({d.Detalhe}).");
            }
            else if (d.Acao == AcaoProcesso.FalhaAoEncerrar)
            {
                _avisoApp = $"{d.Processo.NomeExe} permaneceu aberto. Salve seu trabalho e feche a janela.";
            }
            else if (d.Acao == AcaoProcesso.IgnoradoEditorComDocumentoAberto)
            {
                lock (_trava)
                {
                    if (_editoresLogados.Count >= 128) _editoresLogados.Clear();
                    if (_editoresLogados.Add((d.Processo.Pid, d.Processo.InicioUtc)))
                        _log($"{d.Processo.NomeExe} mantido aberto (documento em edição; sem encerramento forçado).");
                }
            }
        }
    }
}

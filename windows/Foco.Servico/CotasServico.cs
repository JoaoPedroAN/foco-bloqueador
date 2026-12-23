using Foco.Nucleo;
using Foco.Nucleo.Cotas;

namespace Foco.Servico;

/// <summary>
/// Gerencia cotas.json no serviço: restauração pós-reinício, contagem monotônica sem drift,
/// checkpoints atômicos a cada 10 s, reset diário resistente a manipulação de relógio/fuso e defesa fail-closed.
/// Chamado sempre sob a trava interna do MotorServico.
/// </summary>
internal sealed class CotasServico
{
    private readonly string _pasta;
    private readonly Relogios _rel;
    private readonly Action<string> _log;
    private readonly Func<TimeZoneInfo> _fuso;
    private readonly RepositorioCotas _repo;

    private RegistroCotas? _registro;
    private TimeSpan _ancoraMono;
    private TimeSpan _ultimoCheckpointMono;
    private double _restoSegundos;
    private bool _reaplicacaoRedePendente;

    public bool GravacaoPendente { get; private set; }
    public bool PrecisaReaplicarRede => _reaplicacaoRedePendente;
    public void LimparReaplicacaoRedePendente() => _reaplicacaoRedePendente = false;

    public bool PrecisaHoraRede(ListaBloqueio lista, IReadOnlySet<string>? dominiosPorno)
    {
        CarregarSePreciso(lista, dominiosPorno);
        return _registro?.Dia.SemRedeNoDia == true && _rel.Rede.ObterHoraUtc() is null;
    }

    public CotasServico(string pasta, Relogios rel, Action<string> log, Func<TimeZoneInfo>? fuso = null)
    {
        _pasta = pasta;
        _rel = rel;
        _log = log;
        _fuso = fuso ?? (() => TimeZoneInfo.Local);
        _repo = new RepositorioCotas(Path.Combine(pasta, "cotas.json"));
    }

    private DateTimeOffset? Rede() => _rel.Rede.ObterHoraUtc();

    private void CarregarSePreciso(ListaBloqueio lista, IReadOnlySet<string>? dominiosPorno)
    {
        if (_registro is not null) return;
        var mono = _rel.Monotonico.Agora;
        var rede = Rede();
        var fuso = _fuso();

        try
        {
            var carregado = _repo.Carregar(lista, dominiosPorno, _log);
            if (carregado is not null)
            {
                var decorridoMesmoBoot = _rel.Monotonico is RelogioMonotonicoReal
                    ? carregado.Marca?.Decorrido(MarcaDeTempo.Capturar())
                    : null;
                var tinhaAtivos = carregado.Dia.Ativos.Count > 0;
                _registro = MotorCotas.RestaurarAposReinicio(carregado, rede, decorridoMesmoBoot, fuso, lista, dominiosPorno);
                _ancoraMono = mono;
                _ultimoCheckpointMono = mono;
                _restoSegundos = 0;
                if (tinhaAtivos || _registro.Dia.DataLocal != carregado.Dia.DataLocal)
                    TentarGravar(_registro, lista, dominiosPorno);
                return;
            }
        }
        catch (CotasCorrompidasException e)
        {
            var caminho = _repo.Caminho;
            try
            {
                if (File.Exists(caminho))
                    File.Move(caminho, caminho + ".corrompida", overwrite: true);
            }
            catch (IOException) { }
            _log($"cotas.json ilegível ({e.Message}); falha fechada aplicada e arquivo preservado em cotas.json.corrompida.");
        }

        _registro = MotorCotas.CriarEstadoInicial(rede ?? _rel.Sistema.AgoraUtc, semRede: rede is null, fuso);
        _ancoraMono = mono;
        _ultimoCheckpointMono = mono;
        _restoSegundos = 0;
    }

    private void GravarObrigatorio(RegistroCotas novo, ListaBloqueio lista, IReadOnlySet<string>? dominiosPorno)
    {
        if (_rel.Monotonico is RelogioMonotonicoReal)
            novo = novo with { Marca = MarcaDeTempo.Capturar() };
        MotorServico.ComRetentativa("gravar cotas", () => { _repo.Salvar(novo, lista, dominiosPorno); return true; }, _log);
        _registro = novo;
        _ultimoCheckpointMono = _rel.Monotonico.Agora;
        GravacaoPendente = false;
    }

    private void TentarGravar(RegistroCotas novo, ListaBloqueio lista, IReadOnlySet<string>? dominiosPorno)
    {
        try { GravarObrigatorio(novo, lista, dominiosPorno); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GravacaoPendente = true;
            _log($"cotas: gravação pendente ({e.GetType().Name}); nova tentativa no próximo ciclo.");
        }
    }

    private (DateTimeOffset AgoraConfiavelUtc, int SegundosMonotonicos, bool TemRede) MedirTempo()
    {
        var mono = _rel.Monotonico.Agora;
        var delta = mono - _ancoraMono;
        if (delta < TimeSpan.Zero) delta = TimeSpan.Zero;
        _ancoraMono = mono;

        _restoSegundos += delta.TotalSeconds;
        var segs = (int)Math.Floor(_restoSegundos);
        if (segs > 0) _restoSegundos -= segs;

        var rede = Rede();
        var estimada = _registro!.Dia.UltimaHoraUtc + TimeSpan.FromSeconds(segs);
        var agoraConfiavel = rede ?? estimada;
        return (agoraConfiavel, segs, rede is not null);
    }

    public ResultadoAvancoCotas Avancar(bool bloqueioAtivo, ListaBloqueio lista, IReadOnlySet<string>? dominiosPorno)
    {
        CarregarSePreciso(lista, dominiosPorno);
        var (agora, segs, temRede) = MedirTempo();
        var antes = _registro!;
        var res = MotorCotas.Avancar(antes, agora, segs, temRede, bloqueioAtivo, _fuso(), lista, dominiosPorno);
        _registro = res.Estado;
        if (bloqueioAtivo && (res.MudouEstado || res.AlgumaExpirou))
            _reaplicacaoRedePendente = true;

        var mono = _rel.Monotonico.Agora;
        var venceuCheckpoint = res.Estado.Dia.Ativos.Count > 0
            && (mono - _ultimoCheckpointMono) >= TimeSpan.FromSeconds(LimitesCota.IntervaloCheckpointSegundos);

        if (res.MudouEstado || res.AlgumaExpirou || venceuCheckpoint || GravacaoPendente)
        {
            if (res.Estado.Regras.Count > 0 || res.Estado.Dia.ConsumidoSegundos.Count > 0 || File.Exists(_repo.Caminho))
                TentarGravar(res.Estado, lista, dominiosPorno);
            else
                GravacaoPendente = false;
        }

        return res;
    }

    public ResumoCotas LerResumo(bool bloqueioAtivo, bool sessaoCorrompida, ListaBloqueio lista, IReadOnlySet<string>? dominiosPorno)
    {
        Avancar(bloqueioAtivo, lista, dominiosPorno);
        return MotorCotas.GerarResumo(_registro!, bloqueioAtivo, sessaoCorrompida, lista);
    }

    public ResultadoOperacaoCota SalvarRegras(
        IReadOnlyList<RegraCota> proposta,
        bool bloqueioAtivo,
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPorno)
    {
        Avancar(bloqueioAtivo, lista, dominiosPorno);
        var res = MotorCotas.SalvarRegras(_registro!, proposta, bloqueioAtivo, lista, dominiosPorno);
        if (!res.Ok) return res;
        GravarObrigatorio(res.Estado, lista, dominiosPorno);
        _log($"cotas: {res.Estado.Regras.Count} regra(s) salva(s).");
        return res;
    }

    public ResultadoOperacaoCota Ativar(
        TipoAlvoCota tipo,
        string alvo,
        bool bloqueioAtivo,
        bool sessaoCorrompida,
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPorno)
    {
        Avancar(bloqueioAtivo, lista, dominiosPorno);
        var agora = _registro!.Dia.UltimaHoraUtc;
        var res = MotorCotas.Ativar(_registro!, tipo, alvo, bloqueioAtivo, sessaoCorrompida, agora, lista, dominiosPorno);
        if (!res.Ok) return res;
        GravarObrigatorio(res.Estado, lista, dominiosPorno);
        _log($"cotas: liberada sob demanda ({tipo.ParaTexto()}:{alvo}).");
        return res;
    }

    public ResultadoOperacaoCota Pausar(
        TipoAlvoCota tipo,
        string alvo,
        bool bloqueioAtivo,
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPorno)
    {
        Avancar(bloqueioAtivo, lista, dominiosPorno);
        var res = MotorCotas.Pausar(_registro!, tipo, alvo);
        if (!res.Ok) return res;
        GravarObrigatorio(res.Estado, lista, dominiosPorno);
        _log($"cotas: pausada ({tipo.ParaTexto()}:{alvo}).");
        return res;
    }

    public bool PausarTodas(ListaBloqueio lista, IReadOnlySet<string>? dominiosPorno)
    {
        CarregarSePreciso(lista, dominiosPorno);
        if (_registro!.Dia.Ativos.Count == 0) return false;
        var (agora, segs, temRede) = MedirTempo();
        // Contabiliza até o instante exato de saída do bloqueio antes de pausar
        var avancado = MotorCotas.Avancar(_registro!, agora, segs, temRede, bloqueioAtivo: true, _fuso(), lista, dominiosPorno);
        var pausado = MotorCotas.PausarTodas(avancado.Estado);
        _registro = pausado;
        TentarGravar(pausado, lista, dominiosPorno);
        _log("cotas: todas as cotas ativas foram pausadas ao fim do bloqueio.");
        return true;
    }

    public void GravarCheckpointSeNecessario(ListaBloqueio lista, IReadOnlySet<string>? dominiosPorno)
    {
        if (_registro is null) return;
        if (_registro.Dia.Ativos.Count > 0 || GravacaoPendente)
            TentarGravar(_registro, lista, dominiosPorno);
    }

    public ExcecoesCotaAtivas CalcularExcecoes(
        bool bloqueioAtivo,
        bool sessaoCorrompida,
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPorno)
    {
        CarregarSePreciso(lista, dominiosPorno);
        return MotorCotas.CalcularExcecoes(_registro!, bloqueioAtivo, sessaoCorrompida, lista, dominiosPorno);
    }
}

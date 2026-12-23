namespace Foco.Nucleo;

/// <summary>Junta Status, Início e Lista e diz qual painel a janela mostra (só um por vez).</summary>
public sealed class PrincipalViewModel : Observavel
{
    private readonly IClienteServico _cliente;

    public PrincipalViewModel(IClienteServico cliente, IRelogioMonotonico monotonico, Limites limites, Func<DateTimeOffset> agora, TimeZoneInfo? fuso = null)
    {
        _cliente = cliente;
        Status = new StatusViewModel(cliente, monotonico, fuso);
        Inicio = new InicioViewModel(cliente, Status, limites, agora, fuso);
        Agenda = new(cliente as IClienteAgenda);
        Inicio.ConsultarAgenda = () => Agenda.Atual;
        Lista = new ListaViewModel(cliente, Status, fuso);
        Cotas = new CotasViewModel(cliente as IClienteCotas, Status);
        Aviso = new AvisoBloqueioViewModel(agora, fuso);
        Status.PropertyChanged += (_, _) => NotificarPaineis();
        Inicio.PropertyChanged += (_, _) => NotificarPaineis();
    }

    public StatusViewModel Status { get; }
    public InicioViewModel Inicio { get; }
    public AgendaViewModel Agenda { get; }
    public ListaViewModel Lista { get; }
    public CotasViewModel Cotas { get; }
    public AvisoBloqueioViewModel Aviso { get; }

    public bool MostrarIndisponivel => !Status.ServicoDisponivel;
    public bool MostrarAtiva => Status.SessaoAtiva && (!Status.SoAgenda || !Status.PodeIniciar);
    public bool MostrarEscolha => Status.PodeIniciar && Inicio.Fase != FaseInicio.Confirmando;
    public bool MostrarConfirmacao => Status.PodeIniciar && Inicio.Fase == FaseInicio.Confirmando;

    private void NotificarPaineis()
    {
        Notificar(nameof(MostrarIndisponivel)); Notificar(nameof(MostrarAtiva));
        Notificar(nameof(MostrarEscolha)); Notificar(nameof(MostrarConfirmacao));
    }

    /// <summary>Consulta o serviço e, se a sessão mudou ou a lista ainda não veio, atualiza a lista também.</summary>
    public async Task AtualizarAsync()
    {
        var antes = Status.Estado;
        await Status.AtualizarAsync();
        if (Status.ServicoDisponivel) Aviso.Processar(Status.UltimoBloqueioApp);
        if (Status.ServicoDisponivel && (antes != Status.Estado || Lista.Grupos.Count == 0)) await Lista.CarregarAsync();
        if (Status.ServicoDisponivel) await Agenda.CarregarAsync(antes == EstadoServico.Indisponivel);
        if (Status.ServicoDisponivel) await Cotas.CarregarAsync(Lista.ListaAtual);
        NotificarPaineis();
    }
}

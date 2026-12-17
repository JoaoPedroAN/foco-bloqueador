namespace Foco.Nucleo;

/// <summary>Estado puro do aviso visível ("Bloqueado até HH:MM") mostrado pelo app quando um aplicativo listado é encerrado.</summary>
public sealed class AvisoBloqueioViewModel : Observavel
{
    public static readonly TimeSpan JanelaRecenteInicial = TimeSpan.FromSeconds(10);

    private readonly Func<DateTimeOffset> _agora;
    private readonly TimeZoneInfo _fuso;
    private bool _inicializado;
    private long _ultimaSequencia;
    private string _titulo = "";
    private string _detalhe = "";
    private bool _visivel;

    public AvisoBloqueioViewModel(Func<DateTimeOffset> agora, TimeZoneInfo? fuso = null)
    {
        _agora = agora;
        _fuso = fuso ?? TimeZoneInfo.Local;
    }

    public string Titulo { get => _titulo; private set => Definir(ref _titulo, value); }
    public string Detalhe { get => _detalhe; private set => Definir(ref _detalhe, value); }
    public bool Visivel { get => _visivel; private set => Definir(ref _visivel, value); }
    public long SequenciaAtual => _ultimaSequencia;

    public event Action<AvisoBloqueioViewModel>? AoNotificar;

    public static string FormatarTitulo(DateTimeOffset? fimUtc, TimeZoneInfo fuso) =>
        fimUtc is { } f ? $"Bloqueado até {Textos.Hora(f, fuso)}" : "Bloqueado no momento";

    public void Processar(AvisoBloqueioApp? evento)
    {
        if (evento is null || evento.Sequencia <= 0)
        {
            _inicializado = true;
            return;
        }
        if (evento.Sequencia <= _ultimaSequencia) return;

        var primeiraLeituraAntiga = !_inicializado && (_agora() - evento.MomentoUtc) > JanelaRecenteInicial;
        _inicializado = true;
        _ultimaSequencia = evento.Sequencia;
        if (primeiraLeituraAntiga) return;

        Titulo = FormatarTitulo(evento.FimUtc, _fuso);
        Detalhe = $"O aplicativo {evento.Aplicativo} foi encerrado porque está na sua lista de bloqueio.";
        Visivel = true;
        AoNotificar?.Invoke(this);
    }

    public void Dispensar() => Visivel = false;
}

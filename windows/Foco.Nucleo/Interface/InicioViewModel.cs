namespace Foco.Nucleo;

public enum FaseInicio { Escolhendo, Confirmando, Enviando }

public sealed record AtalhoDuracao(string Texto, TimeSpan Duracao, bool Habilitado);

/// <summary>
/// Escolher a duração e confirmar (P4: "não será possível parar até HH:MM"). Nada é enviado ao serviço sem passar pela confirmação.
/// Não existe operação de parar nem de cancelar sessão: "Voltar" só desfaz a escolha ANTES de começar.
/// </summary>
public sealed class InicioViewModel : Observavel
{
    private readonly IClienteServico _cliente;
    private readonly StatusViewModel _status;
    private readonly Limites _limites;
    private readonly Func<DateTimeOffset> _agora;
    private readonly TimeZoneInfo _fuso;
    private FaseInicio _fase = FaseInicio.Escolhendo;
    private TimeSpan? _duracao;
    private string _minutos = "";
    private string? _erro;
    internal Func<Agenda?>? ConsultarAgenda { get; set; }
    private string _textoConfirmacao = "";

    public InicioViewModel(IClienteServico cliente, StatusViewModel status, Limites limites, Func<DateTimeOffset> agora, TimeZoneInfo? fuso = null)
    {
        (_cliente, _status, _limites, _agora, _fuso) = (cliente, status, limites, agora, fuso ?? TimeZoneInfo.Local);
        Atalhos = new[] { 25, 50, 90, 120 }.Select(m =>
        {
            var d = TimeSpan.FromMinutes(m);
            return new AtalhoDuracao(Textos.Duracao(d), d, DentroDosLimites(d));
        }).ToList();
        _status.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(StatusViewModel.Estado)) { Notificar(nameof(PodeIniciar)); if (_status.SessaoAtiva) { _fase = FaseInicio.Escolhendo; Notificar(nameof(Fase)); } } };
    }

    public IReadOnlyList<AtalhoDuracao> Atalhos { get; }
    public bool PodeIniciar => _status.PodeIniciar;
    public FaseInicio Fase { get => _fase; private set => Definir(ref _fase, value); }
    public TimeSpan? Duracao { get => _duracao; private set { if (Definir(ref _duracao, value)) Notificar(nameof(EscolhaTexto)); } }
    public string EscolhaTexto => Duracao is { } d ? $"Escolhido: {Textos.Duracao(d)}" : "";
    public string? Erro { get => _erro; private set => Definir(ref _erro, value); }
    public string TextoConfirmacao { get => _textoConfirmacao; private set => Definir(ref _textoConfirmacao, value); }

    public string MinutosPersonalizados
    {
        get => _minutos;
        set { if (Definir(ref _minutos, value) && !string.IsNullOrWhiteSpace(value)) { Duracao = null; Erro = null; } }
    }

    public string TextoLimites => $"Entre {Textos.Duracao(_limites.Minima)} e {Textos.Duracao(_limites.Maxima)}.";
    private string MensagemLimites => $"A sessão precisa durar entre {Textos.Duracao(_limites.Minima)} e {Textos.Duracao(_limites.Maxima)}.";
    private bool DentroDosLimites(TimeSpan d) => d >= _limites.Minima && d <= _limites.Maxima;

    public void EscolherAtalho(TimeSpan duracao)
    {
        _minutos = ""; Notificar(nameof(MinutosPersonalizados));
        Duracao = duracao; Erro = null;
    }

    /// <summary>Lê o campo livre (minutos inteiros, de 1 a 9999). Devolve falso e explica o erro se não servir.</summary>
    public bool UsarMinutosPersonalizados()
    {
        var texto = (_minutos ?? "").Trim();
        if (!int.TryParse(texto, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var m) || m < 1 || m > 9999)
        {
            Duracao = null;
            Erro = "Digite os minutos como um número inteiro, por exemplo 45.";
            return false;
        }
        Duracao = TimeSpan.FromMinutes(m); Erro = null;
        return true;
    }

    /// <summary>Passo 1: valida a duração e mostra o aviso com a hora em que o bloqueio solta. Ainda não envia nada.</summary>
    public bool PedirConfirmacao()
    {
        if (!PodeIniciar) { Erro = _status.SessaoAtiva ? "Já existe uma sessão em andamento." : "O serviço do Foco não está disponível."; return false; }
        if (Duracao is null)
        {
            if (string.IsNullOrWhiteSpace(_minutos)) { Erro = "Escolha quanto tempo vai durar a sessão."; return false; }
            if (!UsarMinutosPersonalizados()) return false;
        }
        var d = Duracao!.Value;
        if (!DentroDosLimites(d)) { Erro = MensagemLimites; return false; }
        var agora = _agora();
        var agenda = ConsultarAgenda?.Invoke();
        var uniao = agenda?.Consultar(agora, _fuso, d);
        if (uniao is { Fim: null })
        {
            Erro = "A agenda não deixa um intervalo livre. Confira os horários.";
            return false;
        }
        var fim = uniao?.Fim ?? agora + d;
        if (_status.SoAgenda && _status.Fim is { } ate && ate > fim) fim = ate;
        TextoConfirmacao = $"Não será possível parar até {Textos.Hora(fim, _fuso)}. O filtro pode não alcançar sites em navegadores com DNS sobre HTTPS próprio ou vídeos já carregados.";
        TextoConfirmacao += " Previsão provisória, sujeita à hora de rede e à agenda. O filtro encaminha consultas DNS à Cloudflare.";
        Erro = null;
        Fase = FaseInicio.Confirmando;
        return true;
    }

    /// <summary>Desfaz a escolha antes de começar (não cancela sessão nenhuma: ainda não existe).</summary>
    public void Voltar() { if (Fase == FaseInicio.Confirmando) Fase = FaseInicio.Escolhendo; }

    /// <summary>Passo 2: só envia se a confirmação foi pedida e aceita.</summary>
    public async Task<bool> ConfirmarAsync()
    {
        if (Fase != FaseInicio.Confirmando || Duracao is null) return false;
        var d = Duracao.Value;
        Fase = FaseInicio.Enviando;
        try
        {
            var r = await _cliente.IniciarSessaoAsync((int)d.TotalSeconds);
            if (!r.Ok) { Erro = Textos.MensagemDoServico(r.Erro); Fase = FaseInicio.Escolhendo; await _status.AtualizarAsync(); return false; }
            Fase = FaseInicio.Escolhendo; Duracao = null; Erro = null;
            await _status.AtualizarAsync();
            return true;
        }
        catch (ServicoIndisponivelException)
        {
            Fase = FaseInicio.Escolhendo;
            await _status.AtualizarAsync();
            Erro = "Não foi possível falar com o serviço do Foco. Confira o estado antes de tentar novamente.";
            return false;
        }
    }
}

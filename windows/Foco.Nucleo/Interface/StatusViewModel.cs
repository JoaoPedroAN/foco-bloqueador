namespace Foco.Nucleo;

public enum EstadoServico { Conectando, Indisponivel, SemSessao, SessaoAtiva }

/// <summary>O que a tela sabe do serviço: se está de pé e quanto falta da sessão. A contagem anda com o contador monotônico entre as consultas.</summary>
public sealed class StatusViewModel : Observavel
{
    private readonly IClienteServico _cliente;
    private readonly IRelogioMonotonico _mono;
    private readonly TimeZoneInfo _fuso;
    private TimeSpan _restanteNaConsulta;
    private TimeSpan _momentoDaConsulta;
    private DateTimeOffset? _fimUtc;
    private EstadoServico _estado = EstadoServico.Conectando;
    private string _mensagem = "";
    private TimeSpan _restante;
    private bool _provisoria;
    private bool _dnsIncompleto;
    private bool _chromeRecente, _edgeRecente;
    private TimeSpan? _semChrome, _semEdge;
    private string _alertaExtensoes = "";
    public string AlertaExtensoes { get => _alertaExtensoes; private set => Definir(ref _alertaExtensoes, value); }

    public StatusViewModel(IClienteServico cliente, IRelogioMonotonico monotonico, TimeZoneInfo? fuso = null)
    {
        (_cliente, _mono, _fuso) = (cliente, monotonico, fuso ?? TimeZoneInfo.Local);
    }

    public EstadoServico Estado { get => _estado; private set { if (Definir(ref _estado, value)) { Notificar(nameof(SessaoAtiva)); Notificar(nameof(ServicoDisponivel)); } } }
    public bool SoAgenda { get; private set; }
    public string Aviso { get; private set; } = "";
    public string Extensoes { get; private set; } = "Extensões: aguardando resposta do serviço.";
    public bool AguardandoLimpeza => SessaoAtiva && _fimUtc != null && Restante == TimeSpan.Zero;
    public bool PodeIniciar => Aviso.Length == 0 && (Estado == EstadoServico.SemSessao || SessaoAtiva && SoAgenda);
    public string Proxima { get; private set; } = "";
    public DateTimeOffset? Fim => _fimUtc;
    public bool SessaoAtiva => Estado == EstadoServico.SessaoAtiva;
    public bool ServicoDisponivel => Estado is EstadoServico.SemSessao or EstadoServico.SessaoAtiva;
    public string MensagemIndisponivel { get => _mensagem; private set => Definir(ref _mensagem, value); }
    public TimeSpan Restante { get => _restante; private set { if (Definir(ref _restante, value)) Notificar(nameof(RestanteTexto)); } }
    public string RestanteTexto => SessaoAtiva && _fimUtc == null ? "Contínuo" : Textos.Contagem(Restante);
    public bool Provisoria { get => _provisoria; private set => Definir(ref _provisoria, value); }
    public bool DnsIncompleto { get => _dnsIncompleto; private set => Definir(ref _dnsIncompleto, value); }
    public AvisoBloqueioApp? UltimoBloqueioApp { get; private set; }
    public string BloqueioAteTexto => _fimUtc is { } f ? Textos.Hora(f, _fuso) : "sem intervalo";

    public async Task AtualizarAsync()
    {
        try
        {
            var s = await _cliente.StatusAsync();
            _fimUtc = s.FimUtc;
            SoAgenda = s.SoAgenda;
            Proxima = s.Proxima is { } p ? $"Próxima janela · {TimeZoneInfo.ConvertTime(p, _fuso):dd'/'MM HH:mm}" : "";
            UltimoBloqueioApp = s.UltimoBloqueioApp;
            Notificar(nameof(Proxima)); Notificar(nameof(SoAgenda));
            Notificar(nameof(BloqueioAteTexto)); Notificar(nameof(UltimoBloqueioApp));
            Provisoria = s.Provisoria;
            (_chromeRecente, _edgeRecente) = (s.ChromeRecente, s.EdgeRecente);
            static string Ponte(bool recente) => recente ? "contato recente" : "sem contato";
            Extensoes = $"Ponte (últimos 15 s): Chrome · {Ponte(s.ChromeRecente)}   |   Edge · {Ponte(s.EdgeRecente)}";
            Notificar(nameof(Extensoes));
            DnsIncompleto = s.DnsIncompleto;
            var detalhes = s.Pendencias.Length > 0 ? s.Pendencias : s.DnsIncompleto ? "DNS/firewall" : "";
            Aviso = detalhes.Length == 0 ? "" : (s.Ativa ? "Proteção incompleta — " : "Recuperação pendente — ") + detalhes;
            Notificar(nameof(Aviso));
            if (s.Ativa)
            {
                _restanteNaConsulta = TimeSpan.FromSeconds(Math.Max(0, s.RestanteSegundos));
                _momentoDaConsulta = _mono.Agora;
                Restante = _restanteNaConsulta;
                Estado = EstadoServico.SessaoAtiva;
            }
            else
            {
                Restante = TimeSpan.Zero;
                Estado = EstadoServico.SemSessao;
            }
            AtualizarFim();
            if (!SessaoAtiva || AguardandoLimpeza) VerificarExtensoes(false, false);
            MensagemIndisponivel = "";
        }
        catch (ServidorDoPipeInvalidoException)
        {
            Indisponivel("O programa que respondeu não é o serviço do Foco. Por segurança, nada foi enviado. Preserve os arquivos e consulte a recuperação do Foco.");
        }
        catch (ServicoIndisponivelException)
        {
            Indisponivel("O serviço do Foco não respondeu. Confira se está instalado. Se faltar internet, abra a assistência do Foco no menu Iniciar. Preserve os arquivos.");
        }
    }

    private void Indisponivel(string mensagem)
    {
        VerificarExtensoes(false, false);
        // Uma perda de conexão não confirma o fim da recuperação.
        MensagemIndisponivel = mensagem;
        Extensoes = "Extensões: serviço indisponível para confirmar a conexão.";
        SoAgenda = false;
        Proxima = "";
        Provisoria = false;
        Notificar(nameof(Extensoes)); Notificar(nameof(SoAgenda)); Notificar(nameof(Proxima));
        Estado = EstadoServico.Indisponivel;
        Notificar(nameof(PodeIniciar));
    }

    // O serviço já considera os últimos 15 s. A tolerância adicional evita
    // alertas durante a abertura de um navegador ou uma reconexão breve.
    public void VerificarExtensoes(bool chromeAberto, bool edgeAberto)
    {
        var agora = _mono.Agora;
        bool Falta(bool aberto, bool recente, ref TimeSpan? desde)
        {
            if (!SessaoAtiva || AguardandoLimpeza || !aberto || recente)
            {
                desde = null;
                return false;
            }
            desde ??= agora;
            return agora - desde.Value >= TimeSpan.FromSeconds(15);
        }
        var chrome = Falta(chromeAberto, _chromeRecente, ref _semChrome);
        var edge = Falta(edgeAberto, _edgeRecente, ref _semEdge);
        var nomes = chrome && edge ? "Chrome e Edge" : chrome ? "Chrome" : "Edge";
        AlertaExtensoes = chrome || edge
            ? $"{nomes} sem contato com a extensão. Confira se o Foco pessoal está ativo e se a ponte está conectada pelo menu Iniciar."
            : "";
    }

    private void AtualizarFim()
    {
        if (AguardandoLimpeza && Aviso.Length == 0)
        {
            Aviso = "Tempo esgotado. Aguardando confirmação da liberação pelo serviço.";
            Notificar(nameof(Aviso));
        }
        Notificar(nameof(AguardandoLimpeza));
        Notificar(nameof(PodeIniciar));
    }

    /// <summary>Chamado uma vez por segundo pela tela: recalcula o que falta pelo contador monotônico.</summary>
    public void Passo()
    {
        if (!SessaoAtiva) return;
        var r = _restanteNaConsulta - (_mono.Agora - _momentoDaConsulta);
        Restante = r < TimeSpan.Zero ? TimeSpan.Zero : r;
        if (AguardandoLimpeza) AtualizarFim();
    }
}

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

    public StatusViewModel(IClienteServico cliente, IRelogioMonotonico monotonico, TimeZoneInfo? fuso = null)
    {
        (_cliente, _mono, _fuso) = (cliente, monotonico, fuso ?? TimeZoneInfo.Local);
    }

    public EstadoServico Estado { get => _estado; private set { if (Definir(ref _estado, value)) { Notificar(nameof(SessaoAtiva)); Notificar(nameof(ServicoDisponivel)); } } }
    public bool SessaoAtiva => Estado == EstadoServico.SessaoAtiva;
    public bool ServicoDisponivel => Estado is EstadoServico.SemSessao or EstadoServico.SessaoAtiva;
    public string MensagemIndisponivel { get => _mensagem; private set => Definir(ref _mensagem, value); }
    public TimeSpan Restante { get => _restante; private set { if (Definir(ref _restante, value)) Notificar(nameof(RestanteTexto)); } }
    public string RestanteTexto => Textos.Contagem(Restante);
    public bool Provisoria { get => _provisoria; private set => Definir(ref _provisoria, value); }
    public string BloqueioAteTexto => _fimUtc is { } f ? Textos.Hora(f, _fuso) : "";

    public async Task AtualizarAsync()
    {
        try
        {
            var s = await _cliente.StatusAsync();
            _fimUtc = s.FimUtc;
            Notificar(nameof(BloqueioAteTexto));
            Provisoria = s.Provisoria;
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
            MensagemIndisponivel = "";
        }
        catch (ServidorDoPipeInvalidoException)
        {
            Indisponivel("O programa que respondeu não é o serviço do Foco. Por segurança, nada foi enviado. Reinicie o computador ou reinstale o Foco.");
        }
        catch (ServicoIndisponivelException)
        {
            Indisponivel("O serviço do Foco não está instalado ou não está rodando. Reinicie o computador ou reinstale o Foco para poder iniciar sessões.");
        }
    }

    private void Indisponivel(string mensagem)
    {
        MensagemIndisponivel = mensagem;
        Estado = EstadoServico.Indisponivel;
    }

    /// <summary>Chamado uma vez por segundo pela tela: recalcula o que falta pelo contador monotônico.</summary>
    public void Passo()
    {
        if (!SessaoAtiva) return;
        var r = _restanteNaConsulta - (_mono.Agora - _momentoDaConsulta);
        Restante = r < TimeSpan.Zero ? TimeSpan.Zero : r;
    }
}

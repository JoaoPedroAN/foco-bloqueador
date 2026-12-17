using Foco.Nucleo;

namespace Foco.Servico;

/// <summary>Deixa uma ação rodar no máximo uma vez por intervalo (a primeira chamada sempre roda). Usado nas consultas à hora da rede.</summary>
public sealed class LimitadorDeTentativas
{
    private readonly IRelogioMonotonico _mono;
    private readonly TimeSpan _intervalo;
    private TimeSpan? _ultima;

    public LimitadorDeTentativas(IRelogioMonotonico mono, TimeSpan intervalo) => (_mono, _intervalo) = (mono, intervalo);

    public void Tentar(Action acao)
    {
        if (_ultima is not null && _mono.Agora - _ultima.Value < _intervalo) return;
        _ultima = _mono.Agora;
        acao();
    }
}

using Foco.Nucleo;

namespace Foco.Nucleo.Testes.Falsos;

/// <summary>Relógio monotônico controlado pelo teste.</summary>
public sealed class MonotonicoFalso : IRelogioMonotonico
{
    public MonotonicoFalso(TimeSpan inicial) => Agora = inicial;
    public TimeSpan Agora { get; private set; }
    public void Avancar(TimeSpan quanto) => Agora += quanto;
}

/// <summary>Relógio do sistema controlado pelo teste (pode ser mexido para frente e para trás).</summary>
public sealed class SistemaFalso : IRelogioSistema
{
    public DateTimeOffset AgoraUtc { get; set; }
}

/// <summary>Hora da rede controlada pelo teste; Hora == null simula "sem internet".</summary>
public sealed class RedeFalsa : IRelogioRede
{
    public DateTimeOffset? Hora { get; set; }
    public DateTimeOffset? ObterHoraUtc() => Hora;
}

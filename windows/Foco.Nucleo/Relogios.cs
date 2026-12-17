using System.Diagnostics;

namespace Foco.Nucleo;

/// <summary>Contador que só anda para frente e não obedece ao relógio do sistema (seção 3.4).</summary>
public interface IRelogioMonotonico
{
    /// <summary>Tempo decorrido desde uma origem arbitrária (zera quando o aparelho reinicia).</summary>
    TimeSpan Agora { get; }
}

/// <summary>Relógio do sistema (o usuário pode mudá-lo).</summary>
public interface IRelogioSistema
{
    DateTimeOffset AgoraUtc { get; }
}

/// <summary>Hora vinda da internet. Devolve null quando não há rede.</summary>
public interface IRelogioRede
{
    DateTimeOffset? ObterHoraUtc();
}

/// <summary>Os três relógios que o motor usa.</summary>
public sealed record Relogios(IRelogioMonotonico Monotonico, IRelogioSistema Sistema, IRelogioRede Rede);

public sealed class RelogioMonotonicoReal : IRelogioMonotonico
{
    public TimeSpan Agora => Stopwatch.GetElapsedTime(0);
}

public sealed class RelogioSistemaReal : IRelogioSistema
{
    public DateTimeOffset AgoraUtc => DateTimeOffset.UtcNow;
}

/// <summary>Sem internet (a implementação com rede de verdade entra no serviço, W05).</summary>
public sealed class RelogioRedeIndisponivel : IRelogioRede
{
    public DateTimeOffset? ObterHoraUtc() => null;
}

namespace Foco.Nucleo;

/// <summary>Duração mínima e máxima de uma sessão (PLANO P1 e seção 3.3).</summary>
public sealed record Limites(TimeSpan Minima, TimeSpan Maxima)
{
    /// <summary>Produção: 5 min a 12 h.</summary>
    public static readonly Limites Producao = new(TimeSpan.FromMinutes(5), TimeSpan.FromHours(12));

    /// <summary>Dev: 1 a 5 min, para nunca se trancar durante o desenvolvimento.</summary>
    public static readonly Limites Dev = new(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5));

#if DEV
    public static readonly bool EhBuildDev = true;
#else
    public static readonly bool EhBuildDev = false;
#endif

    /// <summary>Limites do build atual (escolhidos na compilação: <c>-p:Dev=true</c> define DEV).</summary>
    public static Limites Atual => EhBuildDev ? Dev : Producao;
}

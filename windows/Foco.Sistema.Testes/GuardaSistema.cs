namespace Foco.Sistema.Testes;

/// <summary>
/// Proteção dos testes de sistema (PLANO 4, regra 1): eles mexem em hosts, serviço, firewall etc.
/// e só podem rodar no GitHub Actions (máquina descartável), nunca no notebook.
/// </summary>
public static class GuardaSistema
{
    /// <summary>Devolve o motivo da recusa, ou null se pode rodar (variável GITHUB_ACTIONS exatamente "true").</summary>
    public static string? MotivoDeRecusa(string? valorGithubActions) =>
        valorGithubActions == "true"
            ? null
            : "Teste de sistema: só roda no GitHub Actions (GITHUB_ACTIONS=true). Ignorado nesta máquina.";
}

/// <summary>Como [Fact], mas fica "ignorado" fora do GitHub Actions.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FatoSistemaAttribute : FactAttribute
{
    public FatoSistemaAttribute() : this(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")) { }

    public FatoSistemaAttribute(string? valorGithubActions)
    {
        Skip = GuardaSistema.MotivoDeRecusa(valorGithubActions);
    }
}

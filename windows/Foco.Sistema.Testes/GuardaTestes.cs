namespace Foco.Sistema.Testes;

public class GuardaTestes
{
    // Teste de sistema: só executa no GitHub Actions; no notebook aparece como "ignorado".
    [FatoSistema]
    [Trait("Categoria", "Sistema")]
    public void Guarda_RecusaForaDoActions()
    {
        // Se chegou aqui, o runner é o do Actions.
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        Assert.Null(GuardaSistema.MotivoDeRecusa(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")));
    }

    // Lógica da guarda (roda em qualquer lugar, não toca no sistema).
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("false")]
    [InlineData("TRUE ")]
    [InlineData("1")]
    public void Guarda_Logica_RecusaQuandoNaoEhActions(string? valor)
    {
        Assert.NotNull(GuardaSistema.MotivoDeRecusa(valor));
    }

    [Fact]
    public void Guarda_Logica_AceitaSoNoActions()
    {
        Assert.Null(GuardaSistema.MotivoDeRecusa("true"));
    }

    [Fact]
    public void Guarda_FatoSistema_IgnoraForaDoActions()
    {
        var fato = new FatoSistemaAttribute(valorGithubActions: null);
        Assert.False(string.IsNullOrEmpty(fato.Skip));
        var noActions = new FatoSistemaAttribute(valorGithubActions: "true");
        Assert.True(string.IsNullOrEmpty(noActions.Skip));
    }
}

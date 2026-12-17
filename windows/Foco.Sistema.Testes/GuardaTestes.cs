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

    [Fact]
    public void Regressao_HashArquivo_ToleraLeituraConcorrente()
    {
        var arq = Path.Combine(Path.GetTempPath(), "foco-hash-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(arq, "127.0.0.1 localhost\r\n");
        try
        {
            using var concorrente = new FileStream(arq, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            var hash = ProvasDoRunner.HashArquivo(arq);
            Assert.Equal(64, hash.Length);
        }
        finally { try { File.Delete(arq); } catch { } }
    }
}

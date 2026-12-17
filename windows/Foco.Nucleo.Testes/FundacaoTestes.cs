using Foco.Nucleo;

namespace Foco.Nucleo.Testes;

public class FundacaoTestes
{
    [Fact]
    public void Fundacao_TesteSentinela()
    {
        Assert.Equal("0.1.0", Versao.Atual);
    }
}

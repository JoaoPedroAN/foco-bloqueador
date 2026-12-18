using System.Net;
using System.Net.Sockets;

namespace Foco.Sistema.Testes;

public class RecuperacaoIsoladaTestes
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void FalhaDaFixtureReprova(int falha)
    {
        var removeu = false;
        Assert.Throws<InvalidOperationException>(() => ServicoFixture.Finalizar(i => i != falha,
            () => { removeu = true; return falha == 5 ? 1 : 0; }));
        Assert.Equal(falha == 5, removeu);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AusenciaNaoProvaZero(bool vazio)
    {
        Assert.False(ProvasDoRunner.ConferirDns(() => vazio ? [] : throw new SocketException((int)SocketError.NoData)));
        Assert.True(ProvasDoRunner.ConferirDns(() => [IPAddress.Any, IPAddress.IPv6Any]));
        Assert.False(ProvasDoRunner.ConferirDns(() => [IPAddress.Any, IPAddress.Loopback]));
    }

    [Fact]
    public void DesinstalacaoExigeEstadoEExclusao()
    {
        var script = File.ReadAllText(Path.Combine(ProvasDoRunner.RaizDoRepositorio(),"ferramentas","instalar-servico.ps1"));
        var trecho = script[script.IndexOf("if ($Desinstalar)", StringComparison.Ordinal)..];
        Assert.Contains("status.ativa", trecho[..trecho.IndexOf("sc.exe stop", StringComparison.Ordinal)]);
        Assert.Contains("1060", trecho[trecho.IndexOf("sc.exe delete", StringComparison.Ordinal)..]);
    }
}

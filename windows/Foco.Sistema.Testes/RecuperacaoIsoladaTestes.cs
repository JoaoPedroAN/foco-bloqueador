using System.Net;
using System.Net.Sockets;

namespace Foco.Sistema.Testes;

public class RecuperacaoIsoladaTestes
{
    [Theory]
    [InlineData("SafeSearch", "adlt_set_moderate", "Moderate")]
    [InlineData("Your country or region requires a strict Bing SafeSearch setting", "", "Strict")]
    [InlineData("SafeSearch", "adlt_set_strict", "Strict")]
    [InlineData("SafeSearch Strict Moderate Off", "", "Inconclusivo")]
    [InlineData("Your country or region requires a strict Bing SafeSearch setting", "adlt_set_moderate", "Inconclusivo")]
    public void BingExigeEstadoInequivoco(string texto, string marcado, string esperado)
        => Assert.Equal(esperado, DnsSistemaTestes.EstadoBing(texto, marcado));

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

    [Theory]
    [InlineData("Start-Sleep -Seconds 30", 4000, 124)]
    [InlineData("exit -1", 20000, -1)]
    [InlineData("exit 0", 20000, 0)]
    public void RemocaoDistinguePrazoDeSaida(string comando, int limite, int esperado)
    {
        // Processo descartável, sem chamar o serviço ou o script de instalação.
        var r = ProvasDoRunner.Executar("powershell.exe",
            $"-NoProfile -NonInteractive -Command \"Write-Output 'FOCO_ETAPA=status'; {comando}\"", limite);
        Assert.Equal(esperado, r.Codigo);
        Assert.Contains("FOCO_ETAPA=status", r.Saida);
        Assert.Equal(esperado == 124, r.Saida.Contains("FOCO_PRAZO"));
    }

    [Fact]
    public void RemocaoExigeSequenciaConfirmada()
    {
        string[] fases = ["status", "originais", "parada", "aguardar", "excluir", "conferir", "ausente"];
        string Log(IEnumerable<string> itens) => string.Join("\n", itens.Select((f,i) => $"FOCO_ETAPA={f} {i}ms"));
        Assert.Equal(0, ServicoFixture.ConferirRemocao(0, Log(fases), null));
        for (int i = 0; i < fases.Length; i++)
        {
            var parcial = Log(fases.Take(i));
            Assert.NotEqual(0, ServicoFixture.ConferirRemocao(0, parcial, null));
            Assert.NotEqual(0, ServicoFixture.ConferirRemocao(0, Log(fases.Where((_,j) => j != i)), null));
        }
        Assert.NotEqual(0, ServicoFixture.ConferirRemocao(0, Log(fases.Reverse()), null));
        Assert.NotEqual(0, ServicoFixture.ConferirRemocao(0, "FOCO_PRAZO\n" + Log(fases), null));
        Assert.Equal(124, ServicoFixture.ConferirRemocao(124, Log(fases), null));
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

using System.Text.Json;
using Foco.Nucleo;
using Foco.Nucleo.Testes.Falsos;
using Foco.Servico;

namespace Foco.Nucleo.Testes;

public class ProcessosTestes : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "foco-w07-" + Guid.NewGuid().ToString("N"));
    private readonly string _hosts;

    public ProcessosTestes()
    {
        Directory.CreateDirectory(_pasta);
        _hosts = Path.Combine(_pasta, "hosts");
        File.WriteAllText(_hosts, "127.0.0.1 localhost\r\n");
    }

    public void Dispose() { try { Directory.Delete(_pasta, true); } catch { } }

    [Fact]
    public void W07_ItemLista_AceitaIdentificadorDeAppDaStore()
    {
        var item = ItemLista.Criar(TipoItem.ProcessoWindows, "store:Exemplo.App_8xx8rvfyw5nnt");
        Assert.NotNull(item);
        Assert.Equal("store:exemplo.app_8xx8rvfyw5nnt", item!.Valor);
    }

    [Fact]
    public void W07_Pipe_StatusExpoeUltimoBloqueioApp()
    {
        var agora = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        var motor = new MotorServico(_pasta,
            new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { }),
            new Relogios(new MonotonicoFalso(TimeSpan.Zero), new SistemaFalso { AgoraUtc = agora }, new RedeFalsa { Hora = agora }),
            Limites.Producao, () => ListaPadrao.Carregar(false), _ => { });
        var doc = JsonDocument.Parse(new ProcessadorComandos(motor).Executar("{\"cmd\":\"status\"}")).RootElement;
        Assert.True(doc.GetProperty("status").TryGetProperty("ultimoBloqueioApp", out _), "status deve expor ultimoBloqueioApp para o app notificar o usuário");
    }

    [Fact]
    public void W07_Trabalhador_IntervaloProcessos_Ate3Segundos()
    {
        var campo = typeof(Trabalhador).GetField("IntervaloProcessos", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        Assert.NotNull(campo);
        var intervalo = Assert.IsType<TimeSpan>(campo!.GetValue(null));
        Assert.True(intervalo > TimeSpan.Zero && intervalo <= TimeSpan.FromSeconds(2), $"IntervaloProcessos deve ser <= 2 s para cumprir limite de 3 s (atual: {intervalo}).");
    }
}

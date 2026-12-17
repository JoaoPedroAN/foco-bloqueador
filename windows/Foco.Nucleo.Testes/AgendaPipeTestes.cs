using System.Text.Json;
using Foco.Nucleo.Testes.Falsos;
using Foco.Servico;

namespace Foco.Nucleo.Testes;

public class AgendaPipeTestes : IDisposable
{
    readonly string pasta = Directory.CreateTempSubdirectory("w12").FullName;
    readonly DateTimeOffset inicio = new(new DateTime(2026, 12, 20, 21, 55, 0, DateTimeKind.Local));
    readonly RedeFalsa rede = new();
    readonly SistemaFalso sistema = new();
    readonly MonotonicoFalso mono = new(TimeSpan.Zero);
    string Hosts => Path.Combine(pasta, "hosts");
    MotorServico motor;
    MotorServico Novo(Action? atualizar = null) => new(pasta, new AplicadorHosts(Hosts, Path.Combine(pasta, "bk"),
        new MontadorHosts(MarcadoresHosts.Producao), () => { }), new Relogios(mono, sistema, rede),
        Limites.Producao, () => ListaPadrao.Carregar(false), _ => { }, atualizar);
    public AgendaPipeTestes()
    {
        File.WriteAllText(Hosts, "original");
        rede.Hora = sistema.AgoraUtc = inicio.ToUniversalTime();
        motor = Novo();
    }
    public void Dispose() => Directory.Delete(pasta, true);
    JsonElement Pedido(string cmd, object[]? horarios = null) =>
        JsonSerializer.Deserialize<JsonElement>(new ProcessadorComandos(motor).Executar(JsonSerializer.Serialize(new { cmd, horarios })));
    [Fact]
    public void Agenda_ManualExpiradaDuranteJanela_NaoRessuscitaSemRede()
    {
        Criar();
        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(10)).Aceita);
        mono.Avancar(TimeSpan.FromMinutes(11));
        rede.Hora = inicio.AddMinutes(11);
        motor.Tick();
        Assert.True(motor.Status().SoAgenda);
        rede.Hora = null;
        sistema.AgoraUtc = inicio.AddDays(4);
        motor = Novo();
        motor.Tick();
        Assert.True(motor.Status().SoAgenda);
    }

    [Fact]
    public void Agenda_OfflineNaoAdiantaPrazo_AoReconectarNemReiniciar()
    {
        rede.Hora = null;
        sistema.AgoraUtc = inicio.AddDays(-7);
        Criar();
        Assert.True(Pedido("salvar-agenda", []).GetProperty("ok").GetBoolean());
        mono.Avancar(TimeSpan.FromHours(1));
        sistema.AgoraUtc = inicio.AddDays(9);
        motor.Tick();
        motor = Novo();
        Assert.True(motor.Status().Ativa);
        rede.Hora = inicio.AddHours(1);
        Assert.Equal(inicio.AddDays(1), motor.LerAgenda().ValeEm);
        rede.Hora = inicio.AddDays(1).AddSeconds(-1);
        Assert.Single(motor.LerAgenda().Horarios);
        rede.Hora = inicio.AddDays(1);
        Assert.Empty(motor.LerAgenda().Horarios);
    }

    [Fact]
    public void Agenda_PipeRecusaDadosInvalidos_EIgnoraPrazoForjado()
    {
        Criar();
        foreach (var dados in new[] { "null", "[null]", "[{}]", """[{"Dias":[0]}]""" })
            Assert.False(LerPedido(dados).GetProperty("ok").GetBoolean());
        Assert.True(LerPedido("[]").GetProperty("ok").GetBoolean());
        Assert.Equal(inicio.AddDays(1), motor.LerAgenda().ValeEm);
        Assert.True(Pedido("cancelar-pendencia").GetProperty("ok").GetBoolean());
        rede.Hora = inicio.AddDays(7).AddMinutes(5);
        Assert.True(Novo().Status().Ativa);
        JsonElement LerPedido(string dados) => JsonSerializer.Deserialize<JsonElement>(new ProcessadorComandos(motor)
            .Executar($$"""{"cmd":"salvar-agenda","horarios":{{dados}},"ValeEm":"2000-01-01","Pendente":[]}"""));
    }

    [Fact]
    public void Agenda_ArquivoDanificado_NaoImpedeSessaoManualNemLiberacao()
    {
        File.WriteAllText(Path.Combine(pasta, "agenda.json"), "{}");
        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(5)).Aceita);
        mono.Avancar(TimeSpan.FromMinutes(6));
        motor.Tick();
        Assert.Equal("original", File.ReadAllText(Hosts));
        Assert.True(File.Exists(Path.Combine(pasta, "agenda.json.corrompida")));
    }

    [Fact]
    public void Agenda_ConsultaRedeAntesDeCriarMesmoComCacheFrio()
    {
        rede.Hora = null;
        sistema.AgoraUtc = inicio.AddHours(-8);
        motor = Novo(() => rede.Hora = inicio.AddMinutes(5));
        Criar();
        Assert.Contains("instagram.com", File.ReadAllText(Hosts));
    }

    [Fact]
    public void Agenda_DesfazerDesligamento_NaoCriaDuplicata()
    {
        Criar();
        Assert.True(Pedido("salvar-agenda", [new Horario([7], "22:00", "06:00", false)]).GetProperty("ok").GetBoolean());
        Assert.True(Pedido("cancelar-pendencia").GetProperty("ok").GetBoolean());
        Assert.True(Assert.Single(motor.LerAgenda().Horarios).Ligado);
    }

    void Criar()
    {
        var r = Pedido("salvar-agenda", [new { Dias = new[] { 7 }, Inicio = "22:00", Fim = "06:00", Ligado = true }]);
        Assert.True(r.GetProperty("ok").GetBoolean(), r.ToString());
    }
    [Fact]
    public void Agenda_ApagarDuranteJanela_Recusado()
    {
        Criar();
        rede.Hora = inicio.AddMinutes(5);
        motor = Novo();
        motor.Tick();
        Assert.Contains("instagram.com", File.ReadAllText(Hosts));
        Assert.False(Pedido("salvar-agenda", []).GetProperty("ok").GetBoolean());
        Assert.False(motor.SalvarLista(motor.LerLista().SemDominio("instagram.com")).Aceita);
        Assert.True(motor.AdicionarALista(ItemLista.Criar(TipoItem.Dominio, "extra.com")!).Aceita);
        Assert.Contains("extra.com", File.ReadAllText(Hosts));
        Assert.True(motor.IniciarSessao(TimeSpan.FromHours(9)).Aceita);
        Assert.Equal(9 * 3600, motor.Status().RestanteSegundos);
    }
    [Fact]
    public void Agenda_AfrouxarForaDaJanela_SoValeEm24h()
    {
        Criar();
        Assert.True(Pedido("salvar-agenda", []).GetProperty("ok").GetBoolean());
        sistema.AgoraUtc = inicio.AddDays(4);
        rede.Hora = inicio.AddMinutes(5);
        motor = Novo();
        motor.Tick();
        Assert.True(motor.Status().Ativa);
        rede.Hora = inicio.AddHours(9);
        motor.Tick();
        Assert.Equal("original", File.ReadAllText(Hosts));
        Assert.True(motor.SalvarLista(motor.LerLista().SemDominio("instagram.com")).Aceita);
        rede.Hora = inicio.AddDays(1).AddSeconds(-1);
        Assert.Single(Pedido("ler-agenda").GetProperty("agenda").GetProperty("Horarios").EnumerateArray());
        rede.Hora = inicio.AddDays(1);
        Assert.Empty(Pedido("ler-agenda").GetProperty("agenda").GetProperty("Horarios").EnumerateArray());
    }
}

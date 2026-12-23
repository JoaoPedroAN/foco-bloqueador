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

    static Horario Diario(string inicio, string fim) => new([1,2,3,4,5,6,7], inicio, fim, true);
    static Horario Manha => Diario("00:00", "12:00");
    static Horario Tarde => Diario("12:00", "00:00");
    string Arquivo => Path.Combine(pasta, "agenda.json");

    [Theory]
    [InlineData("contíguas")]
    [InlineData("sobrepostas")]
    [InlineData("mista")]
    public void Agenda_SemIntervalo_RecusaSemModificarSessaoAgendaOuPrazo(string caso)
    {
        Assert.True(Pedido("salvar-agenda", [Manha]).GetProperty("ok").GetBoolean());
        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(5)).Aceita);
        var antes = File.ReadAllBytes(Arquivo);
        object[] proposta = caso switch
        {
            "contíguas" => [Manha, Tarde],
            "sobrepostas" => [Manha, Diario("10:00", "22:00"), Diario("20:00", "02:00")],
            _ => [Tarde]
        };
        var r = Pedido("salvar-agenda", proposta);
        Assert.False(r.GetProperty("ok").GetBoolean(), caso);
        Assert.Contains("intervalo livre", r.GetProperty("erro").GetString());
        Assert.Equal(antes, File.ReadAllBytes(Arquivo));
        Assert.True(Pedido("cancelar-pendencia").GetProperty("ok").GetBoolean());
        Assert.Equal("00:00", Assert.Single(motor.LerAgenda().Horarios).Inicio);
        Assert.Null(motor.LerAgenda().ValeEm);
        Assert.True(motor.Status().Ativa);
        mono.Avancar(TimeSpan.FromMinutes(6));
        rede.Hora = inicio.AddMinutes(6);
        motor.Tick();
        Assert.Equal("original", File.ReadAllText(Hosts));
    }

    RegistroAgenda Invalido(bool pendente) => new(pendente
        ? new Agenda([Manha], [Manha, Tarde], inicio.AddDays(1))
        : new Agenda([Manha, Tarde], [Tarde], inicio.AddDays(1)), inicio, false);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Agenda_RepositorioRecusaGravarSemanaInteira(bool pendente)
    {
        Criar();
        var antes = File.ReadAllBytes(Arquivo);
        Assert.Throws<JsonException>(() => new RepositorioAgenda(Arquivo).Salvar(Invalido(pendente)));
        Assert.Equal(antes, File.ReadAllBytes(Arquivo));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Agenda_RepositorioRecusaLerSemanaInteira(bool pendente)
    {
        File.WriteAllText(Arquivo, JsonSerializer.Serialize(Invalido(pendente)));
        Assert.ThrowsAny<JsonException>(() => new RepositorioAgenda(Arquivo).Carregar());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Agenda_LegadoInvalido_PreservaManualELiberaForaDaJanela(bool pendente)
    {
        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(5)).Aceita);
        var json = JsonSerializer.Serialize(Invalido(pendente));
        File.WriteAllText(Arquivo, json);
        motor = Novo();
        motor.Tick();
        Assert.True(motor.Status().Ativa);
        Assert.Null(motor.LerAgenda().Pendente);
        Assert.Equal(json, File.ReadAllText(Arquivo + ".corrompida"));
        mono.Avancar(TimeSpan.FromMinutes(6));
        rede.Hora = inicio.AddMinutes(6);
        motor.Tick();
        Assert.Equal("original", File.ReadAllText(Hosts));
        rede.Hora = inicio.AddHours(4);
        Assert.Equal(pendente, Novo().Status().Ativa);
        rede.Hora = inicio.AddDays(2);
        Assert.False(Novo().Status().Ativa);
    }

    [Fact]
    public void Agenda_CacheValidoEvitaConsulta_MasRecuperaHoraQuandoVolta()
    {
        int chamadas = 0;
        motor = Novo(() => { if (++chamadas == 2) rede.Hora = inicio.AddMinutes(5); });
        Criar();
        motor.Tick();
        Assert.Equal(0, chamadas);
        rede.Hora = null;
        sistema.AgoraUtc = inicio.AddDays(3);
        motor.Tick();
        Assert.Equal(1, chamadas);
        motor.Tick();
        Assert.Equal(2, chamadas);
        Assert.Contains("instagram.com", File.ReadAllText(Hosts));
        motor.Tick();
        Assert.Equal(2, chamadas);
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

    [Fact]
    public void Agenda_LegadoUmMinutoComHostsAplicado_QuarentenaELiberaSemLoopDeErro()
    {
        var aplicador = new AplicadorHosts(Hosts, Path.Combine(pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { });
        aplicador.Aplicar(["instagram.com"]);
        Assert.True(aplicador.EstaAplicado());

        var legadoUmMinuto = new RegistroAgenda(
            new Agenda([
                new([1, 2, 3, 4, 5, 6, 7], "00:00", "12:00", true),
                new([1, 2, 3, 4, 5, 6], "12:00", "00:00", true),
                new([7], "12:00", "23:59", true),
            ]),
            inicio.ToUniversalTime(),
            false);
        var json = JsonSerializer.Serialize(legadoUmMinuto);
        File.WriteAllText(Arquivo, json);

        motor = Novo();
        motor.Tick();

        Assert.False(motor.Status().Ativa);
        Assert.Empty(motor.LerAgenda().Horarios);
        Assert.Equal("original", File.ReadAllText(Hosts));
        Assert.True(File.Exists(Arquivo + ".corrompida"));
        Assert.Equal(json, File.ReadAllText(Arquivo + ".corrompida"));
    }

    [Fact]
    public void Agenda_RecuperacaoOffline_ComLegado24h_LimpaHostsEQuarentena()
    {
        var aplicador = new AplicadorHosts(Hosts, Path.Combine(pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { });
        aplicador.Aplicar(["instagram.com"]);
        var legado = new RegistroAgenda(new Agenda([Manha, Tarde]), inicio.ToUniversalTime(), false);
        File.WriteAllText(Arquivo, JsonSerializer.Serialize(legado));

        var cfg = ConfigServico.Producao with { PastaDados = pasta };
        var dns = new Foco.Servico.Dns.AplicadorDnsRede(
            Path.Combine(pasta, "dns-manifesto.json"), cfg, "simulado.exe", new SemRedeTeste(),
            caminhoCoordenacao: Path.Combine(pasta, "coord", "dns-coordenacao.json"));

        var codigo = RecuperacaoOffline.ConferirOuReparar(pasta, reparar: true, () => true, aplicador, dns);
        Assert.True(codigo is 0 or 1);
        Assert.Equal("original", File.ReadAllText(Hosts));
        Assert.True(File.Exists(Arquivo + ".corrompida"));
        Assert.False(File.Exists(Arquivo));
    }

    sealed class SemRedeTeste : Foco.Servico.Dns.ISistemaDnsRede
    {
        public IReadOnlyList<Foco.Nucleo.Dns.ConfiguracaoDnsInterface> ObterInterfacesAtivas() => [];
        public bool AlgumaRegraFirewallPresente(string grupo) => false;
        public bool RegrasFirewallAtivas(string grupo, string? exe) => false;
        public void AplicarDnsLoopback(Foco.Nucleo.Dns.ConfiguracaoDnsInterface placa) => throw new InvalidOperationException();
        public void RestaurarDnsInterface(Foco.Nucleo.Dns.ConfiguracaoDnsInterface placa) => throw new InvalidOperationException();
        public void LimparCacheDns() => throw new InvalidOperationException();
        public void GarantirRegrasFirewall(string grupo, string? exe) => throw new InvalidOperationException();
        public void RemoverRegrasFirewall(string grupo) => throw new InvalidOperationException();
    }
}

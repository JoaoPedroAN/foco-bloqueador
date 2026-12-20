using System.Text.Json;
using Foco.Nucleo;
using Foco.Nucleo.Testes.Falsos;
using Foco.Servico;

namespace Foco.Nucleo.Testes;

/// <summary>W05, tarefa 4: protocolo do named pipe. Cano de teste com nome único; não instala nada e não toca no hosts real.</summary>
public class ServicoPipeTestes : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "foco-w05p-" + Guid.NewGuid().ToString("N"));
    private readonly string _hosts;
    private readonly MotorServico _motor;
    private readonly ProcessadorComandos _proc;

    public ServicoPipeTestes()
    {
        Directory.CreateDirectory(_pasta);
        _hosts = Path.Combine(_pasta, "hosts");
        File.WriteAllText(_hosts, "127.0.0.1 localhost\r\n");
        _motor = new MotorServico(_pasta,
            new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { }),
            new Relogios(new MonotonicoFalso(TimeSpan.FromHours(1)), new SistemaFalso { AgoraUtc = DateTimeOffset.UtcNow }, new RedeFalsa { Hora = DateTimeOffset.UtcNow }),
            Limites.Producao, () => ListaPadrao.Carregar(false), _ => { });
        _proc = new ProcessadorComandos(_motor);
    }
    public void Dispose() { try { Directory.Delete(_pasta, true); } catch { } }

    private static JsonElement Ler(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void Remocao_ReducaoEmEsperaMesmoSemProximaJanela()
    {
        JsonElement Estado() => Ler(_proc.Executar("""{"cmd":"status"}""")).GetProperty("status");
        Assert.False(Estado().GetProperty("agendaPendente").GetBoolean());
        var dia = ((int)DateTime.Now.DayOfWeek + 2) % 7 + 1;
        Assert.Null(_motor.AlterarAgenda([new([dia], "10:00", "11:00", true)]));
        Assert.Null(_motor.AlterarAgenda([]));
        var s = Estado();
        Assert.False(s.GetProperty("ativa").GetBoolean());
        Assert.Equal(JsonValueKind.Null, s.GetProperty("proxima").ValueKind);
        Assert.True(s.GetProperty("agendaPendente").GetBoolean());
        Assert.Null(_motor.AlterarAgenda(null));
        Assert.False(Estado().GetProperty("agendaPendente").GetBoolean());
        Assert.Equal(JsonValueKind.String, Estado().GetProperty("proxima").ValueKind);
    }

    [Fact]
    public void R6_ContatoDaExtensaoExpiraSemDependerDoRelogioCivil()
    {
        var tempo = new MonotonicoFalso(TimeSpan.Zero);
        var proc = new ProcessadorComandos(_motor, tempo: tempo);
        bool Recente() => Ler(proc.Executar("""{"cmd":"status"}""")).GetProperty("status").GetProperty("chromeRecente").GetBoolean();
        Assert.False(Recente());
        proc.Executar("""{"cmd":"estado-extensao","navegador":"chrome"}""");
        Assert.True(Recente());
        tempo.Avancar(TimeSpan.FromSeconds(15));
        Assert.False(Recente());
    }

    [Fact]
    public void R6_PonteApenasEstadoSemHistoricoNemMutacao()
    {
        var leitura = Ler(_proc.Executar("""{"cmd":"estado-extensao","navegador":"edge"}"""));
        Assert.True(leitura.GetProperty("ok").GetBoolean());
        Assert.False(leitura.GetProperty("status").GetProperty("ativa").GetBoolean());
        Assert.False(Ler(_proc.Executar("""{"cmd":"estado-extensao","navegador":"chrome","url":"https://example.org"}""")).GetProperty("ok").GetBoolean());
        var estado = Ler(_proc.Executar("""{"cmd":"status"}""")).GetProperty("status");
        Assert.True(estado.GetProperty("edgeRecente").GetBoolean());
        Assert.False(estado.GetProperty("chromeRecente").GetBoolean());
        Assert.False(_motor.Status().Ativa);
    }

    [Theory]
    [InlineData("parar")]
    [InlineData("cancelar-sessao")]
    [InlineData("stop")]
    [InlineData("remover-bloqueio")]
    [InlineData("")]
    [InlineData("STATUS ")]
    public void Comando_Desconhecido_Recusado_ENadaMuda(string cmd)
    {
        _motor.IniciarSessao(TimeSpan.FromMinutes(30));
        var r = Ler(_proc.Executar(JsonSerializer.Serialize(new { cmd })));
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal("comando_desconhecido", r.GetProperty("erro").GetString());
        Assert.True(_motor.Status().Ativa);
    }

    [Theory]
    [InlineData("isto nao e json")]
    [InlineData("[1,2]")]
    [InlineData("{}")]
    [InlineData("{\"cmd\":5}")]
    public void EntradaMalFormada_Recusada_SemTravar(string linha)
    {
        var r = Ler(_proc.Executar(linha));
        Assert.False(r.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public void Status_IniciarSessao_LerLista_AdicionarALista_SalvarLista()
    {
        var s = Ler(_proc.Executar("{\"cmd\":\"status\"}"));
        Assert.True(s.GetProperty("ok").GetBoolean());
        Assert.False(s.GetProperty("status").GetProperty("ativa").GetBoolean());

        var i = Ler(_proc.Executar("{\"cmd\":\"iniciar-sessao\",\"segundos\":1800}"));
        Assert.True(i.GetProperty("ok").GetBoolean());
        Assert.True(i.GetProperty("status").GetProperty("ativa").GetBoolean());

        var curta = Ler(_proc.Executar("{\"cmd\":\"iniciar-sessao\",\"segundos\":10}"));
        Assert.False(curta.GetProperty("ok").GetBoolean());

        var lista = ListaBloqueio.DeJson(Ler(_proc.Executar("{\"cmd\":\"ler-lista\"}")).GetProperty("lista").GetRawText());
        Assert.True(lista.Bloqueia("instagram.com"));

        var add = Ler(_proc.Executar("{\"cmd\":\"adicionar-a-lista\",\"tipo\":\"Dominio\",\"valor\":\"Novo-Site.com\"}"));
        Assert.True(add.GetProperty("ok").GetBoolean());
        Assert.True(_motor.LerLista().Bloqueia("novo-site.com"));

        var sem = lista.SemDominio("instagram.com").ParaJson();
        var salvar = Ler(_proc.Executar(JsonSerializer.Serialize(new { cmd = "salvar-lista", lista = JsonDocument.Parse(sem).RootElement })));
        Assert.False(salvar.GetProperty("ok").GetBoolean()); // sessão ativa: recusado
        Assert.Contains("travada", salvar.GetProperty("erro").GetString());
    }

    [Fact]
    public async Task PeloCanoDeVerdade_StatusEParar()
    {
        var nome = "foco-teste-" + Guid.NewGuid().ToString("N");
        using var cts = new CancellationTokenSource();
        var servidor = new ServidorPipe(nome, _proc);
        var tarefa = Task.Run(() => servidor.ExecutarAsync(cts.Token));
        try
        {
            var r = Ler(await ClientePipe.EnviarAsync(nome, "{\"cmd\":\"status\"}", TimeSpan.FromSeconds(5)));
            Assert.True(r.GetProperty("ok").GetBoolean());
            var parar = Ler(await ClientePipe.EnviarAsync(nome, "{\"cmd\":\"parar\"}", TimeSpan.FromSeconds(5)));
            Assert.Equal("comando_desconhecido", parar.GetProperty("erro").GetString());
            // várias conexões em seguida
            for (var k = 0; k < 5; k++)
                Assert.True(Ler(await ClientePipe.EnviarAsync(nome, "{\"cmd\":\"status\"}", TimeSpan.FromSeconds(5))).GetProperty("ok").GetBoolean());
        }
        finally { cts.Cancel(); try { await tarefa; } catch (OperationCanceledException) { } }
    }

    [Fact]
    public void Configuracao_ProducaoEDev_TemNomesEPastasSeparados()
    {
        Assert.Equal("FocoServico", ConfigServico.Producao.NomeServico);
        Assert.Equal("FocoServicoDev", ConfigServico.Dev.NomeServico);
        Assert.NotEqual(ConfigServico.Producao.NomePipe, ConfigServico.Dev.NomePipe);
        Assert.NotEqual(ConfigServico.Producao.PastaDados, ConfigServico.Dev.PastaDados);
        Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), ConfigServico.Producao.PastaDados);
        Assert.Equal(ConfigServico.Dev.PastaDados, ConfigServico.Para(dev: true).PastaDados);
    }
}

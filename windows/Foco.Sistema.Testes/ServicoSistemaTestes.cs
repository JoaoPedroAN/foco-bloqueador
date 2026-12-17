using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Foco.Nucleo;
using Foco.Servico;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

/// <summary>
/// Instala o serviço de verdade (build DEV publicado em FOCO_SERVICO_EXE) no runner do Actions e o maltrata.
/// NUNCA roda no notebook: [FatoSistema] só libera com GITHUB_ACTIONS=true, e o instalar-servico.ps1 também recusa.
/// </summary>
public sealed class ServicoFixture : IDisposable
{
    public const string Nome = "FocoServico";
    public string? Exe { get; } = Environment.GetEnvironmentVariable("FOCO_SERVICO_EXE");
    public string HashOriginal { get; }
    public bool Instalado { get; private set; }
    public string Pipe => ConfigServico.Dev.NomePipe;

    public ServicoFixture()
    {
        HashOriginal = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" && File.Exists(CaminhoHosts) ? HashHosts() : "";
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" || string.IsNullOrEmpty(Exe)) return; // fora do Actions: nada acontece
        var script = Path.Combine(RaizDoRepositorio(), "ferramentas", "instalar-servico.ps1");
        var (cod, saida) = Executar("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Exe \"{Exe}\" -Nome {Nome} -PastaDados \"{ConfigServico.Dev.PastaDados}\"");
        Instalado = cod == 0;
        if (!Instalado) throw new InvalidOperationException("Falha ao instalar o serviço no runner:\n" + saida);
        Assert.True(EsperarAte(() => Estado() == "RUNNING", TimeSpan.FromSeconds(20)), "serviço não ficou RUNNING");
    }

    public string Estado() => Regex.Match(Executar("sc.exe", $"query {Nome}").Saida, @"STATE\s*:\s*\d+\s+(\w+)").Groups[1].Value;
    public int Pid() => int.Parse(Regex.Match(Executar("sc.exe", $"queryex {Nome}").Saida, @"PID\s*:\s*(\d+)").Groups[1].Value);

    public async Task<JsonElement> Enviar(object pedido)
    {
        Exception? ultimo = null;
        for (var i = 0; i < 40; i++)
        {
            try { return await ProvasDoRunner.Pipe(Pipe, pedido); }
            catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException) { ultimo = e; await Task.Delay(500); }
        }
        CopiarLogDoServico("servico-log-pipe-falhou.txt");
        throw new InvalidOperationException("pipe do serviço não respondeu", ultimo);
    }

    public static void CopiarLogDoServico(string nome)
    {
        try { if (PastaEvidencias is not null) File.Copy(ConfigServico.Dev.ArquivoLog, Path.Combine(PastaEvidencias, nome), overwrite: true); } catch (IOException) { }
    }

    public async Task<JsonElement> Status() => (await Enviar(new { cmd = "status" })).GetProperty("status");

    /// <summary>Usa a sessão em curso se ainda tiver 30 s ou mais; senão espera acabar e começa uma de 1 min (limite do build DEV).</summary>
    public async Task GarantirSessao()
    {
        var s = await Status();
        if (s.GetProperty("ativa").GetBoolean() && s.GetProperty("restanteSegundos").GetDouble() >= 30) return;
        while ((await Status()).GetProperty("ativa").GetBoolean()) await Task.Delay(2000);
        var r = await Enviar(new { cmd = "iniciar-sessao", segundos = 60 });
        Assert.True(r.GetProperty("ok").GetBoolean(), r.ToString());
    }

    /// <summary>Lista de produção (instagram, youtube, t.me...) no lugar da lista de dev do build DEV; só vale fora de sessão.</summary>
    public async Task UsarListaDeProducao()
    {
        while ((await Status()).GetProperty("ativa").GetBoolean()) await Task.Delay(2000);
        var lista = JsonDocument.Parse(ListaPadrao.Carregar(dev: false).ParaJson()).RootElement;
        var r = await Enviar(new { cmd = "salvar-lista", lista });
        Assert.True(r.GetProperty("ok").GetBoolean(), r.ToString());
    }

    public void Dispose()
    {
        if (!Instalado) return;
        // Não existe "parar": espera a última sessão acabar e o serviço soltar o hosts antes de desinstalar,
        // senão o bloco ficaria para trás e atrapalharia os testes seguintes.
        EsperarAte(() => !Status().GetAwaiter().GetResult().GetProperty("ativa").GetBoolean(), TimeSpan.FromSeconds(100), 2000);
        EsperarAte(() => HashHosts() == HashOriginal, TimeSpan.FromSeconds(15));
        EsperarAte(() => !File.Exists(Path.Combine(ConfigServico.Dev.PastaDados, "politicas-manifesto.json")), TimeSpan.FromSeconds(15));
        CopiarLogDoServico("servico.log");
        var script = Path.Combine(RaizDoRepositorio(), "ferramentas", "instalar-servico.ps1");
        Executar("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Exe x -Nome {Nome} -Desinstalar");
    }
}

[Collection("Sistema")]
public class ServicoSistemaTestes : IClassFixture<ServicoFixture>
{
    private readonly ServicoFixture _s;
    public ServicoSistemaTestes(ServicoFixture s) => _s = s;

    [FatoSistema, Trait("Categoria", "Sistema")]
    public Task Servico_JanelaAgendadaComeca_BloqueiaInstagram() => VerificarJanela(true);

    [FatoSistema, Trait("Categoria", "Sistema")]
    public Task Servico_JanelaAgendadaTermina_Libera() => VerificarJanela(false);

    private async Task VerificarJanela(bool reiniciar)
    {
        await _s.UsarListaDeProducao();
        var arquivo = Path.Combine(ConfigServico.Dev.PastaDados, "hora-agenda-dev.txt");
        var noite = new DateTimeOffset(new DateTime(2026, 12, 20, 22, 0, 0, DateTimeKind.Local));
        void Hora(int minutos)
        {
            File.WriteAllText(arquivo + ".tmp", noite.AddMinutes(minutos).ToString("o"));
            File.Move(arquivo + ".tmp", arquivo, true);
        }
        try
        {
            Hora(-1);
            Assert.True(EsperarAte(() => HashHosts() == _s.HashOriginal && !EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(15)));
            var r = await _s.Enviar(new { cmd = "salvar-agenda", horarios = new[] { new Horario([7], "22:00", "06:00", true) } });
            Assert.True(r.GetProperty("ok").GetBoolean(), r.ToString());
            Assert.False((await _s.Status()).GetProperty("ativa").GetBoolean());
            Hora(0);
            Assert.True(EsperarAte(() => EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(20)));
            Assert.True((await _s.Status()).GetProperty("soAgenda").GetBoolean());
            Assert.False((await _s.Enviar(new { cmd = "salvar-agenda", horarios = Array.Empty<Horario>() })).GetProperty("ok").GetBoolean());
            if (reiniciar)
            {
                Assert.Equal(0, Executar("sc.exe", "stop FocoServico").Codigo);
                Assert.True(EsperarAte(() => _s.Estado() == "STOPPED", TimeSpan.FromSeconds(20)));
                Assert.Equal(0, Executar("sc.exe", "start FocoServico").Codigo);
                Assert.True((await _s.Status()).GetProperty("soAgenda").GetBoolean());
                var log = Registrar("03b-agenda-bloqueada.png",
                    $"Get-Service FocoServico; Get-Content '{arquivo}'; Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,IPAddress");
                Assert.Contains("0.0.0.0", log);
            }
            Hora(480);
            Assert.True(EsperarAte(() => HashHosts() == _s.HashOriginal && !EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(20)));
            Assert.False((await _s.Status()).GetProperty("ativa").GetBoolean());
            if (!reiniciar) Registrar("03c-agenda-liberada.png",
                $@"Get-Content '{arquivo}'; Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,IPAddress; Get-FileHash $env:SystemRoot\System32\drivers\etc\hosts | Format-List Hash");
        }
        finally
        {
            Hora(480);
            try
            {
                var r = await _s.Enviar(new { cmd = "salvar-agenda", horarios = Array.Empty<Horario>() });
                Assert.True(r.GetProperty("ok").GetBoolean());
                Hora(480 + 1440);
                Assert.Empty((await _s.Enviar(new { cmd = "ler-agenda" })).GetProperty("agenda").GetProperty("Horarios").EnumerateArray());
            }
            finally { File.Delete(arquivo); }
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public void Servico_Instalado_RodaComoLocalSystem_EReiniciaSozinho()
    {
        var cim = Registrar("servico-1-localsystem.png",
            "Get-CimInstance Win32_Service | Where-Object Name -eq FocoServico | Format-List Name,State,StartMode,StartName,PathName; sc.exe qfailure FocoServico");
        Assert.Contains("LocalSystem", cim);
        Assert.Contains("Auto", cim);
        Assert.Equal(3, Regex.Matches(cim, "RESTART", RegexOptions.IgnoreCase).Count);
        Assert.Contains("1000", cim);
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Servico_IniciaSessaoPeloPipe_BloqueiaInstagram()
    {
        await _s.UsarListaDeProducao();
        Assert.True(EsperarAte(() => !EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(15)), "antes da sessão o site tem de abrir (o serviço solta o hosts em até 5 s depois do fim da sessão anterior)");
        var r = await _s.Enviar(new { cmd = "iniciar-sessao", segundos = 60 });
        Assert.True(r.GetProperty("ok").GetBoolean(), r.ToString());
        Assert.True(EsperarAte(() => EstaBloqueado("instagram.com") && EstaBloqueado("www.youtube.com"), TimeSpan.FromSeconds(10)));
        Assert.False(EstaBloqueado("example.com"));
        Registrar("servico-2-bloqueando.png",
            "Get-Service FocoServico | Format-Table Name,Status,StartType; (Get-CimInstance Win32_Service | Where-Object Name -eq FocoServico).StartName; Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,IPAddress; Resolve-DnsName example.com -Type A | Format-Table Name,Type,IPAddress");
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Servico_ComandoParar_RecusadoPeloPipeDeVerdade()
    {
        await _s.GarantirSessao();
        var r = await _s.Enviar(new { cmd = "parar" });
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal("comando_desconhecido", r.GetProperty("erro").GetString());
        Assert.True((await _s.Status()).GetProperty("ativa").GetBoolean());
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Servico_AdicaoDuranteSessao_BloqueiaNaHora()
    {
        await _s.UsarListaDeProducao();
        await _s.GarantirSessao();
        Assert.True(EsperarAte(() => !EstaBloqueado("example.org"), TimeSpan.FromSeconds(15)));
        var r = await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "Dominio", valor = "example.org" });
        Assert.True(r.GetProperty("ok").GetBoolean(), r.ToString());
        Assert.True(EsperarAte(() => EstaBloqueado("example.org"), TimeSpan.FromSeconds(10)), "example.org deveria bloquear em até 10 s");
        Registrar("servico-3-adicao-na-hora.png", "Resolve-DnsName example.org -Type A | Format-Table Name,Type,IPAddress");
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Servico_MortoComTaskkill_VoltaEm5s()
    {
        await _s.UsarListaDeProducao();
        await _s.GarantirSessao();
        var pidAntes = _s.Pid();
        var sw = Stopwatch.StartNew();
        var (cod, saida) = Executar("taskkill.exe", $"/F /PID {pidAntes}");
        Assert.True(cod == 0, saida);
        Assert.True(EsperarAte(() => _s.Estado() == "RUNNING" && _s.Pid() != pidAntes && _s.Pid() != 0, TimeSpan.FromSeconds(5), 100),
            $"o serviço não voltou em 5 s (estado {_s.Estado()})");
        var volta = sw.Elapsed;
        var s = await _s.Status();
        Assert.True(s.GetProperty("ativa").GetBoolean(), "a sessão tem de sobreviver à morte do serviço");
        Assert.True(EsperarAte(() => EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(10)));
        Registrar("servico-4-morto-e-voltou.png",
            $"'PID antes: {pidAntes}'; 'voltou em {volta.TotalSeconds:F1} s'; Get-CimInstance Win32_Service | Where-Object Name -eq FocoServico | Format-List State,ProcessId,StartName; Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,IPAddress");
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Servico_ReiniciadoComSessaoAtiva_ReaplicaBloqueio()
    {
        await _s.UsarListaDeProducao();
        await _s.GarantirSessao();
        // "reinício": para o serviço; com ele parado alguém limpa o hosts; ao religar o bloqueio tem de voltar
        Assert.Equal(0, Executar("sc.exe", "stop FocoServico").Codigo);
        Assert.True(EsperarAte(() => _s.Estado() == "STOPPED", TimeSpan.FromSeconds(20)));
        var texto = File.ReadAllText(CaminhoHosts, System.Text.Encoding.Latin1);
        var limpo = Regex.Replace(texto, @"# FOCO-DEV-INICIO.*?# FOCO-DEV-FIM\r?\n?", "", RegexOptions.Singleline);
        File.WriteAllText(CaminhoHosts, limpo, System.Text.Encoding.Latin1);
        Executar("ipconfig.exe", "/flushdns");
        Assert.False(EstaBloqueado("instagram.com"), "com o serviço parado e o hosts limpo, o site deveria abrir");
        Assert.Equal(0, Executar("sc.exe", "start FocoServico").Codigo);
        Assert.True(EsperarAte(() => EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(15)), "o bloqueio deveria voltar em até 15 s");
        Assert.True((await _s.Status()).GetProperty("ativa").GetBoolean());
        Registrar("servico-5-reiniciado-reaplicou.png", "Get-Service FocoServico | Format-Table Name,Status; Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,IPAddress");
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Servico_SessaoTermina_RemoveBloqueio()
    {
        await _s.UsarListaDeProducao();
        await _s.GarantirSessao();
        Assert.True(EsperarAte(() => EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(10)));
        // espera a sessão de 1 min acabar sozinha (não existe "parar")
        Assert.True(EsperarAte(() => !_s.Status().Result.GetProperty("ativa").GetBoolean(), TimeSpan.FromSeconds(80), 1000));
        Assert.True(EsperarAte(() => !EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(10)), "o bloqueio deveria sair");
        Assert.True(EsperarAte(() => HashHosts() == _s.HashOriginal, TimeSpan.FromSeconds(10)), "o hosts deveria voltar idêntico ao original");
        Registrar("servico-6-terminou-e-liberou.png",
            $"Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,IPAddress; 'hash agora : ' + (Get-FileHash $env:SystemRoot\\System32\\drivers\\etc\\hosts -Algorithm SHA256).Hash; 'hash antes  : {_s.HashOriginal}'; Get-Content C:\\ProgramData\\FocoDev\\servico.log -Encoding UTF8 -Tail 15");
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Servico_SessaoEAdicaoR3EReinicio_AplicaERevertePoliticasSemResiduos()
    {
        var reg = new RegistroWindowsPoliticas(permitirSistemaReal: false);
        var manifesto = Path.Combine(ConfigServico.Dev.PastaDados, "politicas-manifesto.json");

        await _s.UsarListaDeProducao();
        Assert.True(EsperarAte(() => !File.Exists(manifesto), TimeSpan.FromSeconds(15)), "fora de bloqueio não deve existir manifesto de políticas");

        var r = await _s.Enviar(new { cmd = "iniciar-sessao", segundos = 60 });
        Assert.True(r.GetProperty("ok").GetBoolean(), r.ToString());

        Assert.True(EsperarAte(() =>
            File.Exists(manifesto)
            && Equals(reg.LerValores(@"SOFTWARE\Policies\Google\Chrome").GetValueOrDefault("DnsOverHttpsMode")?.Valor, "off")
            && Equals(reg.LerValores(@"SOFTWARE\Policies\Microsoft\Edge").GetValueOrDefault("DnsOverHttpsMode")?.Valor, "off")
            && Equals(reg.LerValores(@"SOFTWARE\Policies\BraveSoftware\Brave").GetValueOrDefault("DnsOverHttpsMode")?.Valor, "off"),
            TimeSpan.FromSeconds(15)), "serviço deve aplicar DoH=off e manifesto nos navegadores");

        Assert.Contains(reg.LerValores(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist").Values, v => Equals(v.Valor, "instagram.com"));

        // Adição em sessão (R3): atualiza URLBlocklist na hora
        var add = await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "Dominio", valor = "r3-runner.example" });
        Assert.True(add.GetProperty("ok").GetBoolean(), add.ToString());
        Assert.True(EsperarAte(() =>
            reg.LerValores(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist").Values.Any(v => Equals(v.Valor, "r3-runner.example")),
            TimeSpan.FromSeconds(10)), "adição R3 deve aparecer em URLBlocklist");

        // Reinício após remoção externa com serviço parado -> serviço reaplica
        Assert.Equal(0, Executar("sc.exe", "stop FocoServico").Codigo);
        Assert.True(EsperarAte(() => _s.Estado() == "STOPPED", TimeSpan.FromSeconds(20)));
        reg.RemoverValor(@"SOFTWARE\Policies\Google\Chrome", "DnsOverHttpsMode");
        Assert.Equal(0, Executar("sc.exe", "start FocoServico").Codigo);
        Assert.True(EsperarAte(() =>
            Equals(reg.LerValores(@"SOFTWARE\Policies\Google\Chrome").GetValueOrDefault("DnsOverHttpsMode")?.Valor, "off"),
            TimeSpan.FromSeconds(15)), "serviço reiniciado deve reaplicar políticas");

        // Fim da sessão -> tudo revertido sem resíduos (R4)
        Assert.True(EsperarAte(() => !_s.Status().Result.GetProperty("ativa").GetBoolean(), TimeSpan.FromSeconds(80), 1000));
        Assert.True(EsperarAte(() => !File.Exists(manifesto), TimeSpan.FromSeconds(15)), "manifesto deve sumir ao fim da sessão");
        Assert.DoesNotContain(reg.LerValores(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist").Values, v => Equals(v.Valor, "instagram.com"));
        Assert.DoesNotContain(reg.LerValores(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist").Values, v => Equals(v.Valor, "r3-runner.example"));
        Assert.False(reg.ChaveExiste(@"SOFTWARE\Policies\BraveSoftware\Brave"));

        Registrar("politicas-servico-fim.png",
            "'politicas revertidas pelo servico sem residuos'; 'manifesto existe: ' + (Test-Path 'C:\\ProgramData\\FocoDev\\politicas-manifesto.json')");
    }
}

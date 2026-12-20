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
    public static readonly string Nome = ConfigServico.Dev.NomeServico;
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
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 40 && sw.Elapsed < TimeSpan.FromSeconds(90); i++)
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

    public async Task EsperarSemBloqueioAsync(TimeSpan? limite = null)
    {
        var max = limite ?? TimeSpan.FromSeconds(110);
        var sw = Stopwatch.StartNew();
        while (true)
        {
            var st = await Status();
            if (!st.GetProperty("ativa").GetBoolean() && !st.GetProperty("dnsIncompleto").GetBoolean()
                && st.GetProperty("pendencias").GetString() == "") return;
            if (sw.Elapsed >= max)
                throw new TimeoutException($"Bloqueio não encerrou em {max.TotalSeconds:F0} s (status={st}).");
            await Task.Delay(1000);
        }
    }

    /// <summary>Usa a sessão em curso se ainda tiver 30 s ou mais; senão espera acabar e começa uma de 1 min (limite do build DEV).</summary>
    public async Task GarantirSessao()
    {
        var s = await Status();
        if (s.GetProperty("ativa").GetBoolean() && s.GetProperty("restanteSegundos").GetDouble() >= 30) return;
        await EsperarSemBloqueioAsync();
        var r = await Enviar(new { cmd = "iniciar-sessao", segundos = 60 });
        Assert.True(r.GetProperty("ok").GetBoolean(), r.ToString());
    }

    /// <summary>Lista de produção (instagram, youtube, t.me...) no lugar da lista de dev do build DEV; só vale fora de sessão.</summary>
    public async Task UsarListaDeProducao()
    {
        await EsperarSemBloqueioAsync();
        var lista = JsonDocument.Parse(ListaPadrao.Carregar(dev: false).ParaJson()).RootElement;
        var r = await Enviar(new { cmd = "salvar-lista", lista });
        Assert.True(r.GetProperty("ok").GetBoolean(), r.ToString());
    }

    public void Dispose() => Remover();

    internal void Remover(string? scriptDeTeste = null)
    {
        if (!Instalado) return;
        // Não existe "parar": espera a última sessão acabar e o serviço soltar o hosts antes de desinstalar,
        // senão o bloco ficaria para trás e atrapalharia os testes seguintes.
        try { VerificarERemover(scriptDeTeste); }
        catch
        {
            CopiarLogDoServico("fixture-antes-emergencia.log");
            if (PastaEvidencias != null)
                File.WriteAllText(Path.Combine(PastaEvidencias, "fixture-falha.log"),
                    $"Serviço={Estado()} HostsOriginal={HashHosts() == HashOriginal}");
            throw;
        }
    }

    private bool LimpezaConfirmada()
    {
        var st = Status().GetAwaiter().GetResult();
        if (st.GetProperty("ativa").GetBoolean() || st.GetProperty("dnsIncompleto").GetBoolean()
            || !string.IsNullOrEmpty(st.GetProperty("pendencias").GetString())) return false;
        // O vigia pode limpar os manifestos antes de o motor gravar o saldo
        // final. Não começar a comparação do desinstalador nesse intervalo.
        try
        {
            var salvo = new RepositorioSessao(ConfigServico.Dev.ArquivoSessao).Carregar();
            return salvo == null || salvo.UltimoHorarioUtc == salvo.FimUtc;
        }
        catch (IOException) { return false; }
    }

    private void VerificarERemover(string? scriptDeTeste)
    {
        Finalizar(etapa => etapa switch
        {
            0 => EsperarAte(LimpezaConfirmada, TimeSpan.FromSeconds(100), 2000),
            1 => EsperarAte(() => HashHosts() == HashOriginal, TimeSpan.FromSeconds(15)),
            2 => EsperarAte(() => !File.Exists(Path.Combine(ConfigServico.Dev.PastaDados, "politicas-manifesto.json")), TimeSpan.FromSeconds(15)),
            3 => EsperarAte(() => !File.Exists(Path.Combine(ConfigServico.Dev.PastaDados, "endurecimento-manifesto.json")), TimeSpan.FromSeconds(15)),
            4 => EsperarAte(() => !File.Exists(Path.Combine(ConfigServico.Dev.PastaDados, "dns-manifesto.json")), TimeSpan.FromSeconds(15)),
            _ => throw new ArgumentOutOfRangeException(nameof(etapa))
        }, () =>
        {
            CopiarLogDoServico("servico.log");
            var script = scriptDeTeste ?? Path.Combine(RaizDoRepositorio(), "ferramentas", "instalar-servico.ps1");
            var resultado = Executar("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{script}\" -Exe x -Nome {Nome} -Desinstalar");
            return ConferirRemocao(resultado.Codigo, resultado.Saida, PastaEvidencias);
        });
    }

    internal static int ConferirRemocao(int codigo, string saida, string? pasta)
    {
        string[] esperadas = ["status", "originais", "parada", "aguardar", "excluir", "conferir", "ausente"];
        var linhas = saida.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var prazo = linhas.Contains("FOCO_PRAZO");
        var fases = linhas.Select(l => Regex.Match(l, @"^FOCO_ETAPA=([a-z]+) [0-9]+ms$"))
            .Where(m => m.Success && esperadas.Contains(m.Groups[1].Value)).ToArray();
        var nomes = fases.Select(m => m.Groups[1].Value).ToArray();
        var final = codigo != 0 ? codigo : prazo ? 124 : nomes.SequenceEqual(esperadas) ? 0 : 125;
        if (pasta != null)
        {
            var registro = fases.Select(m => m.Value).ToList();
            registro.AddRange(linhas.Where(l => Regex.IsMatch(l, @"^FOCO_ERRO=[A-Za-z]+ linha=\d+ categoria=[A-Za-z]+$")));
            if (prazo) registro.Add("FOCO_PRAZO");
            registro.Add($"ultima={nomes.LastOrDefault() ?? "inicio"} saida={codigo} codigo={final}");
            File.AppendAllLines(Path.Combine(pasta, "remocao-dev.log"), registro);
        }
        return final;
    }

    internal static void Finalizar(Func<int, bool> verificar, Func<int> remover)
    {
        string[] etapas = ["sessão", "hosts", "políticas", "permissões", "DNS"];
        for (int etapa = 0; etapa < etapas.Length; etapa++)
            if (!verificar(etapa))
                throw new InvalidOperationException($"Limpeza não confirmada antes da remoção: {etapas[etapa]}.");
        var codigo = remover();
        if (codigo != 0) throw new InvalidOperationException($"Desinstalação recusada ou incompleta ({codigo}).");
    }
}

[Collection("Sistema")]
public partial class ServicoSistemaTestes : IClassFixture<ServicoFixture>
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
                PararServicoSemVigiaComoSystem(ServicoFixture.Nome, ConfigServico.Dev.NomeTarefaVigia);
                Assert.True(EsperarAte(() => _s.Estado() == "STOPPED", TimeSpan.FromSeconds(20)));
                Assert.Equal(0, Executar("sc.exe", $"start {ServicoFixture.Nome}").Codigo);
                Assert.True((await _s.Status()).GetProperty("soAgenda").GetBoolean());
                var log = Registrar("03b-agenda-bloqueada.png",
                    $"Get-Service {ServicoFixture.Nome}; Get-Content '{arquivo}'; Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,IPAddress");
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
                await _s.EsperarSemBloqueioAsync();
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
            $"Get-CimInstance Win32_Service | Where-Object Name -eq {ServicoFixture.Nome} | Format-List Name,State,StartMode,StartName,PathName; sc.exe qfailure {ServicoFixture.Nome}");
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
            $"Get-Service {ServicoFixture.Nome} | Format-Table Name,Status,StartType; (Get-CimInstance Win32_Service | Where-Object Name -eq {ServicoFixture.Nome}).StartName; Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,IPAddress; Resolve-DnsName example.com -Type A | Format-Table Name,Type,IPAddress");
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
            $"'PID antes: {pidAntes}'; 'voltou em {volta.TotalSeconds:F1} s'; Get-CimInstance Win32_Service | Where-Object Name -eq {ServicoFixture.Nome} | Format-List State,ProcessId,StartName; Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,IPAddress");
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Servico_ReiniciadoComSessaoAtiva_ReaplicaBloqueio()
    {
        await _s.UsarListaDeProducao();
        await _s.GarantirSessao();
        // "reinício": para o serviço (sem vigia) e limpa o hosts via SYSTEM (W08 protege ambos contra admin comum); ao religar o bloqueio tem de voltar
        PararServicoSemVigiaComoSystem(ServicoFixture.Nome, ConfigServico.Dev.NomeTarefaVigia);
        Assert.True(EsperarAte(() => _s.Estado() == "STOPPED", TimeSpan.FromSeconds(20)));
        var (codHosts, saidaHosts) = ExecutarComoSystem(
            "$p = \"$env:SystemRoot\\System32\\drivers\\etc\\hosts\"; " +
            "$enc = [Text.Encoding]::GetEncoding(28591); " +
            // Somente na preparação. Releia o arquivo se o Windows negar o compartilhamento.
            "for ($n = 0; ; $n++) { try { " +
            "$t = [IO.File]::ReadAllText($p, $enc); " +
            "$limpo = [regex]::Replace($t, '# FOCO-DEV-INICIO.*?# FOCO-DEV-FIM\\r?\\n?', '', 'Singleline'); " +
            "[IO.File]::WriteAllText($p, $limpo, $enc); " +
            "break } catch { $e = $_.Exception.GetBaseException(); " +
            "if ($n -ge 20 -or $e -isnot [IO.IOException] -or ($e.HResult -band 65535) -ne 32) { throw }; " +
            "Start-Sleep -Milliseconds 100 } }; " +
            "ipconfig.exe /flushdns | Out-Null");
        try
        {
            Assert.True(codHosts == 0, saidaHosts);
            Assert.DoesNotContain("# FOCO-DEV-INICIO", File.ReadAllText(CaminhoHosts));
        }
        finally
        {
            var iniciou = Executar("sc.exe", $"start {ServicoFixture.Nome}");
            Assert.True(iniciou.Codigo == 0, iniciou.Saida);
        }
        var marcador = false;
        var resposta = false;
        Assert.True(EsperarAte(() =>
        {
            try { marcador = File.ReadAllText(CaminhoHosts).Contains("# FOCO-DEV-INICIO"); }
            catch (IOException e) when ((e.HResult & 0xffff) == 32)
            {
                // Um escritor ainda mantém o hosts aberto. Repetir dentro dos mesmos 15 s.
                marcador = false;
                return false;
            }
            if (!marcador) return false;
            var consulta = Executar("powershell.exe",
                "-NoProfile -Command \"(Resolve-DnsName instagram.com -Type A -DnsOnly -QuickTimeout -ErrorAction Stop).IPAddress\"", 3000);
            resposta = consulta.Codigo == 0 && consulta.Saida.Trim() == "0.0.0.0";
            return resposta;
        }, TimeSpan.FromSeconds(15)), $"Reinício em 15 s. Marcador presente={marcador}, resposta A zerada={resposta}.");
        Assert.True((await _s.Status()).GetProperty("ativa").GetBoolean());
        Registrar("servico-5-reiniciado-reaplicou.png", $"Get-Service {ServicoFixture.Nome} | Format-Table Name,Status; Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,IPAddress");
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

}

using System.Text.Json;
using Foco.Nucleo;
using Foco.Nucleo.Testes.Falsos;
using Foco.Servico;

namespace Foco.Nucleo.Testes;

internal sealed class ProcessosSistemaFalso : IProcessosSistema
{
    public int PidAtual { get; set; } = 9999;
    public string? PastaAplicacaoAtual { get; set; } = @"C:\Program Files\Foco";
    public int? SessaoAtivaId { get; set; } = 1;
    public string? UsuarioAtivoSid { get; set; } = "S-1-5-21-1000-2000-3000-1001";
    public List<ProcessoObservado> Processos { get; } = [];
    public Func<int, IdentidadeProcesso?>? AoRevalidar { get; set; }
    public Func<IdentidadeProcesso, bool, ResultadoFechamentoSuave>? AoFecharSuave { get; set; }
    public Func<IdentidadeProcesso, bool>? AoEncerrarForcado { get; set; }
    public Action? AntesDeListar { get; set; }

    public int ChamadasListar { get; private set; }
    public List<(int Pid, bool Editor)> FechamentosSuaves { get; } = [];
    public List<int> EncerramentosForcados { get; } = [];

    public (int? SessaoId, string? UsuarioSid) ObterSessaoInterativaAtiva() => (SessaoAtivaId, UsuarioAtivoSid);

    public IReadOnlyList<ProcessoObservado> Listar()
    {
        ChamadasListar++;
        AntesDeListar?.Invoke();
        return Processos.ToList();
    }

    public IdentidadeProcesso? Revalidar(int pid) =>
        AoRevalidar is not null ? AoRevalidar(pid) : Processos.FirstOrDefault(p => p.Id.Pid == pid)?.Id;

    public ResultadoFechamentoSuave TentarFecharSuave(IdentidadeProcesso processo, bool verificarEditorSemDocumento)
    {
        FechamentosSuaves.Add((processo.Pid, verificarEditorSemDocumento));
        if (AoFecharSuave is not null) return AoFecharSuave(processo, verificarEditorSemDocumento);
        return ResultadoFechamentoSuave.Fechou;
    }

    public bool TentarEncerrarForcado(IdentidadeProcesso processo)
    {
        EncerramentosForcados.Add(processo.Pid);
        return AoEncerrarForcado is null || AoEncerrarForcado(processo);
    }
}

public class ProcessosTestes : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private const string SidUsuario = "S-1-5-21-1000-2000-3000-1001";
    private const string SidOutroUsuario = "S-1-5-21-1000-2000-3000-1002";

    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "foco-w07-" + Guid.NewGuid().ToString("N"));
    private readonly string _hosts;

    public ProcessosTestes()
    {
        Directory.CreateDirectory(_pasta);
        _hosts = Path.Combine(_pasta, "hosts");
        File.WriteAllText(_hosts, "127.0.0.1 localhost\r\n");
    }

    public void Dispose() { try { Directory.Delete(_pasta, true); } catch { } }

    private static IdentidadeProcesso Id(int pid, string exe, string? pacoteStore = null, int sessao = 1,
        string? sid = SidUsuario, string? caminho = null, bool? editor = null, bool ehFoco = false) =>
        new(pid, T0.AddMinutes(-5), exe, caminho ?? $@"C:\Apps\{exe}", pacoteStore, sessao, sid,
            editor ?? ProcessosProtegidos.EhEditor(exe), ehFoco);

    private static ListaBloqueio ListaCom(params string[] processos) => new()
    {
        Grupos = [new GrupoBloqueio { Id = "apps", Nome = "Apps", Ativo = true, ProcessosWindows = processos.Select(p => ItemLista.Criar(TipoItem.ProcessoWindows, p)!.Valor).ToArray() }]
    };

    // ---- Identificação exata (executável e app da Store) ----

    [Fact]
    public void W07_ItemLista_AceitaIdentificadorDeAppDaStore()
    {
        var item = ItemLista.Criar(TipoItem.ProcessoWindows, "  STORE:Exemplo.App_8xx8rvfyw5nnt ");
        Assert.NotNull(item);
        Assert.Equal("store:exemplo.app_8xx8rvfyw5nnt", item!.Valor);
        Assert.Equal("exemplo.app_8xx8rvfyw5nnt", ItemLista.ExtrairPacoteStore(item.Valor));
    }

    [Theory]
    [InlineData("store:")]
    [InlineData("store:invalido")]
    [InlineData("store:a..b_1234567890123")]
    [InlineData("store:App_curto")]
    [InlineData("store:App Com Espaco_1234567890123")]
    public void ItemLista_RejeitaPacoteStoreInvalido(string entrada)
    {
        Assert.Null(ItemLista.Criar(TipoItem.ProcessoWindows, entrada));
    }

    [Fact]
    public void Lista_IdentificacaoExata_NaoCasaSubstringsNemParecidos()
    {
        var lista = ListaCom("telegram.exe", "store:exemplo.app_8xx8rvfyw5nnt");
        Assert.True(lista.BloqueiaProcesso("Telegram.exe"));
        Assert.True(lista.BloqueiaProcesso(@"C:\Program Files\Telegram Desktop\Telegram.exe"));
        Assert.False(lista.BloqueiaProcesso("nottelegram.exe"));
        Assert.False(lista.BloqueiaProcesso("tele.exe"));
        Assert.False(lista.BloqueiaProcesso("telegram_updater.exe"));

        Assert.True(lista.BloqueiaPacoteStore("Exemplo.App_8xx8rvfyw5nnt"));
        Assert.False(lista.BloqueiaPacoteStore("Exemplo.App.Outro_8xx8rvfyw5nnt"));
        Assert.False(lista.BloqueiaPacoteStore("Exemplo.App"));
    }

    // ---- Decisões isoladas do MonitorProcessos ----

    [Fact]
    public void Monitor_ForaDoBloqueio_NaoListaNemInterfere()
    {
        var sys = new ProcessosSistemaFalso();
        sys.Processos.Add(new(Id(100, "telegram.exe")));
        var monitor = new MonitorProcessos(sys);

        var decisoes = monitor.Verificar(() => new(false, null, ListaCom("telegram.exe")));
        Assert.Empty(decisoes);
        Assert.Equal(0, sys.ChamadasListar);
        Assert.Empty(sys.FechamentosSuaves);
        Assert.Empty(sys.EncerramentosForcados);

        var aval = monitor.Avaliar(new(Id(100, "telegram.exe")), new(false, null, ListaCom("telegram.exe")), 1, SidUsuario);
        Assert.Equal(AcaoProcesso.IgnoradoForaDoBloqueio, aval.Acao);
    }

    [Fact]
    public void R5_DesconhecidoComDialogoNaoRecebeKill()
    {
        var sys = new ProcessosSistemaFalso();
        sys.Processos.Add(new(Id(101, "editorinedito.exe")));
        sys.AoFecharSuave = (_, _) => ResultadoFechamentoSuave.AindaAberto;
        new MonitorProcessos(sys).Verificar(() => new(true, T0.AddMinutes(5), ListaCom("editorinedito.exe")));
        Assert.Single(sys.FechamentosSuaves);
        Assert.Empty(sys.EncerramentosForcados);
    }

    [Theory]
    [InlineData(ResultadoFechamentoSuave.AindaAberto)]
    [InlineData(ResultadoFechamentoSuave.Indisponivel)]
    public void C04_HomonimoDoTelegram_NomeECaminhoNaoAutorizamForca(ResultadoFechamentoSuave resposta)
    {
        var sys = new ProcessosSistemaFalso { AoFecharSuave = (_, _) => resposta };
        sys.Processos.Add(new(Id(103, "Telegram.exe", caminho: @"C:\Program Files\Telegram Desktop\Telegram.exe")));
        var d = Assert.Single(new MonitorProcessos(sys).Verificar(
            () => new(true, T0.AddMinutes(5), ListaCom("telegram.exe")), (_, _) => Assert.Fail("Aviso indevido.")));
        Assert.Empty(sys.EncerramentosForcados);
        Assert.Equal(AcaoProcesso.FalhaAoEncerrar, d.Acao);
    }

    [Theory]
    [InlineData("telegram.exe")]
    [InlineData("editorinedito.exe")]
    public void C04_ConfirmacaoDeSalvarJaAberta_NaoRecebeNemFechamentoSuave(string nome)
    {
        var sys = new ProcessosSistemaFalso();
        sys.Processos.Add(new(Id(104, nome), TemDialogoSalvar: true));
        var d = Assert.Single(new MonitorProcessos(sys).Verificar(() => new(true, T0.AddMinutes(5), ListaCom(nome))));
        Assert.Empty(sys.FechamentosSuaves);
        Assert.Empty(sys.EncerramentosForcados);
        Assert.Equal(AcaoProcesso.FalhaAoEncerrar, d.Acao);
    }

    [Fact]
    public void C04_EditorDesconhecidoComMarcadorDeAlteracao_NaoRecebeFechamento()
    {
        var sys = new ProcessosSistemaFalso();
        sys.Processos.Add(new(Id(104, "editorinedito.exe"), TituloJanela: "*aula.txt"));
        var d = Assert.Single(new MonitorProcessos(sys).Verificar(() => new(true, T0.AddMinutes(5), ListaCom("editorinedito.exe"))));
        Assert.Equal(AcaoProcesso.FalhaAoEncerrar, d.Acao);
        Assert.Empty(sys.FechamentosSuaves);
        Assert.Empty(sys.EncerramentosForcados);
    }

    [Fact]
    public void C04_EditorDesconhecido_RecusaUmaVez_PreservaTrabalhoEAvisaSemAnunciarEncerramento()
    {
        var sys = new ProcessosSistemaFalso { AoFecharSuave = (_, _) => ResultadoFechamentoSuave.AindaAberto };
        var motor = new MotorServico(_pasta,
            new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { }),
            new Relogios(new MonotonicoFalso(TimeSpan.Zero), new SistemaFalso { AgoraUtc = T0 }, new RedeFalsa { Hora = T0 }),
            Limites.Producao, () => ListaCom("editorinedito.exe", "msedge.exe"), _ => { }, null, new MonitorProcessos(sys));
        var editor = Id(105, "editorinedito.exe");
        sys.Processos.Add(new(editor));
        sys.Processos.Add(new(Id(106, "msedge.exe"), TituloJanela: "Aula no Drive"));
        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(5)).Aceita);
        motor.MonitorarProcessos();
        motor.MonitorarProcessos();
        Assert.Equal([(105, false)], sys.FechamentosSuaves);
        Assert.Empty(sys.EncerramentosForcados);
        Assert.Null(motor.Status().UltimoBloqueioApp);
        Assert.Contains("Salve", motor.Status().Pendencias);

        // Outra instância reutilizou o PID. A recusa anterior não é dela.
        sys.Processos[0] = new(editor with { InicioUtc = T0 });
        motor.MonitorarProcessos();
        Assert.Equal([(105, false), (105, false)], sys.FechamentosSuaves);
        Assert.Empty(sys.EncerramentosForcados);
    }

    [Theory]
    [InlineData("caminho", 1)]
    [InlineData("inicio", 1)]
    [InlineData("caminho", 2)]
    [InlineData("inicio", 2)]
    [InlineData("foco", 2)]
    [InlineData("editor", 2)]
    [InlineData("sid", 2)]
    [InlineData("sessao", 2)]
    [InlineData("pacote", 2)]
    public void C04_IdentidadeMudaDuranteRevalidacao_AcaoCancelada(string campo, int etapa)
    {
        var sys = new ProcessosSistemaFalso { AoFecharSuave = (_, _) => ResultadoFechamentoSuave.TelegramAutenticadoOculto };
        var original = Id(107, "telegram.exe");
        sys.Processos.Add(new(original));
        var leituras = 0;
        sys.AoRevalidar = _ => ++leituras < etapa ? original : campo switch
        {
            "caminho" => original with { CaminhoExe = @"C:\Aulas\Telegram.exe" },
            "inicio" => original with { InicioUtc = original.InicioUtc.AddTicks(1) },
            "foco" => original with { EhFoco = true },
            "editor" => original with { EhEditor = true },
            "sid" => original with { UsuarioSid = SidOutroUsuario },
            "sessao" => original with { SessaoId = 2 },
            "pacote" => original with { PacoteStore = "estudo.app_8xx8rvfyw5nnt" },
            _ => throw new ArgumentException(campo)
        };
        var d = Assert.Single(new MonitorProcessos(sys).Verificar(() => new(true, T0.AddMinutes(5), ListaCom("telegram.exe"))));
        Assert.Equal(AcaoProcesso.IgnoradoIdentidadeAlterada, d.Acao);
        Assert.Equal(etapa - 1, sys.FechamentosSuaves.Count);
        Assert.Empty(sys.EncerramentosForcados);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    public void C04_ExpiracaoOuTrocaDeUsuarioDuranteRevalidacao_NaoAge(int etapa, bool trocarUsuario)
    {
        var sys = new ProcessosSistemaFalso { AoFecharSuave = (_, _) => ResultadoFechamentoSuave.TelegramAutenticadoOculto };
        var id = Id(108, "telegram.exe");
        sys.Processos.Add(new(id));
        var ativo = true;
        var leituras = 0;
        sys.AoRevalidar = _ =>
        {
            if (++leituras == etapa)
            {
                if (trocarUsuario) sys.UsuarioAtivoSid = SidOutroUsuario;
                else ativo = false;
            }
            return id;
        };
        var d = Assert.Single(new MonitorProcessos(sys).Verificar(() => new(ativo, T0.AddMinutes(5), ListaCom("telegram.exe"))));
        Assert.Equal(trocarUsuario ? AcaoProcesso.IgnoradoProtegido : AcaoProcesso.IgnoradoForaDoBloqueio, d.Acao);
        Assert.Equal(etapa - 1, sys.FechamentosSuaves.Count);
        Assert.Empty(sys.EncerramentosForcados);
    }

    [Theory]
    [InlineData(ResultadoFechamentoSuave.Fechou)]
    [InlineData(ResultadoFechamentoSuave.AindaAberto)]
    [InlineData(ResultadoFechamentoSuave.TelegramAutenticadoOculto)]
    public void C04_ExpiraDuranteFechamento_NaoForcaNaoNotificaNemPassaAoProximo(ResultadoFechamentoSuave resposta)
    {
        var sys = new ProcessosSistemaFalso();
        sys.Processos.Add(new(Id(109, "telegram.exe")));
        sys.Processos.Add(new(Id(110, "telegram.exe")));
        var ativo = true;
        sys.AoFecharSuave = (_, _) => { ativo = false; return resposta; };
        var decisoes = new MonitorProcessos(sys).Verificar(
            () => new(ativo, T0.AddMinutes(5), ListaCom("telegram.exe")), (_, _) => Assert.Fail("Aviso após o fim."));
        Assert.Equal(AcaoProcesso.IgnoradoForaDoBloqueio, Assert.Single(decisoes).Acao);
        Assert.Equal([(109, false)], sys.FechamentosSuaves);
        Assert.Empty(sys.EncerramentosForcados);
    }

    [Theory]
    [InlineData("editorinedito.exe", null)]
    [InlineData("telegram.exe", "outro.app_8xx8rvfyw5nnt")]
    public void C04_NaoAceitaAutorizacaoIncompativelComIdentidade(string nome, string? pacote)
    {
        var sys = new ProcessosSistemaFalso { AoFecharSuave = (_, _) => ResultadoFechamentoSuave.TelegramAutenticadoOculto };
        sys.Processos.Add(new(Id(111, nome, pacote)));
        new MonitorProcessos(sys).Verificar(() => new(true, T0.AddMinutes(5), ListaCom(nome)));
        Assert.Empty(sys.EncerramentosForcados);
    }

    [Fact]
    public void C04_SeBloqueioTerminarDuranteUltimaAcao_NaoPublicaAvisoAntigo()
    {
        var ativo = true;
        var sys = new ProcessosSistemaFalso
        {
            AoFecharSuave = (_, _) => ResultadoFechamentoSuave.TelegramAutenticadoOculto,
            AoEncerrarForcado = _ => { ativo = false; return true; }
        };
        sys.Processos.Add(new(Id(112, "telegram.exe")));
        sys.Processos.Add(new(Id(113, "telegram.exe")));
        new MonitorProcessos(sys).Verificar(() => new(ativo, T0.AddMinutes(5), ListaCom("telegram.exe")),
            (_, _) => Assert.Fail("Aviso após o fim."));
        Assert.Equal([112], sys.EncerramentosForcados);
        Assert.Single(sys.FechamentosSuaves);
    }

    [Theory]
    [InlineData("Telegram FZ-LLC", true)]
    [InlineData("Telegram Messenger Inc.", true)]
    [InlineData("Telegram Desktop - Estudo", false)]
    [InlineData("Microsoft Windows", false)]
    [InlineData("", false)]
    public void C04_PublicadorDoCertificadoVerificado_ExigeCorrespondenciaExata(string nome, bool esperado) =>
        Assert.Equal(esperado, SistemaProcessosWindows.PublicadorTelegram(nome));

    [Theory]
    [InlineData(true, 1, 10, true)]
    [InlineData(false, 1, 10, false)]
    [InlineData(true, 0, 10, false)]
    [InlineData(true, 0.2, 200, false)]
    [InlineData(true, 60, 3001, false)]
    public void C04_Auxiliar_DescontaLatenciaDoStatusEDescartaAcaoAtrasada(bool ativa, double saldo, long latencia, bool esperado)
    {
        var status = new StatusRemoto(ativa, saldo, T0.AddMinutes(5), false, false);
        Assert.Equal(esperado, SistemaProcessosWindows.DentroDoPrazo(status, 100, 100, 100 + latencia));
    }

    [Theory]
    [InlineData("#32770", "Salvar como", false)]
    [InlineData("Editor", "*Notas de aula", false)]
    [InlineData("Editor", "Notas (Unsaved)", false)]
    [InlineData("Editor", "Notas", true)]
    public void C04_AuxiliarMesmoParaNaoEditor_RespeitaSalvar(string classe, string titulo, bool permitido) =>
        Assert.Equal(permitido, SistemaProcessosWindows.JanelaSegura(classe, titulo));

    [Fact]
    public void C04_ArquivoSemAssinatura_NuncaAutenticaTelegram()
    {
        var arquivo = Path.Combine(_pasta, "Telegram.exe");
        File.WriteAllText(arquivo, "Telegram FZ-LLC");
        Assert.False(SistemaProcessosWindows.TelegramAssinado(arquivo));
    }

    [Fact]
    public void Monitor_AppListado_FechamentoSuaveEFallbackForcado()
    {
        var sys = new ProcessosSistemaFalso();
        sys.Processos.Add(new(Id(101, "suave.exe")));
        sys.Processos.Add(new(Id(102, "telegram.exe")));
        sys.AoFecharSuave = (p, _) => p.Pid == 101 ? ResultadoFechamentoSuave.Fechou : ResultadoFechamentoSuave.TelegramAutenticadoOculto;
        var monitor = new MonitorProcessos(sys);
        var encerrados = new List<string>();

        var decisoes = monitor.Verificar(() => new(true, T0.AddMinutes(30), ListaCom("suave.exe", "telegram.exe")),
            (app, _) => encerrados.Add(app));

        Assert.Contains(decisoes, d => d.Processo.Pid == 101 && d.Acao == AcaoProcesso.EncerradoSuave);
        Assert.Contains(decisoes, d => d.Processo.Pid == 102 && d.Acao == AcaoProcesso.EncerradoForcado);
        Assert.Equal([102], sys.EncerramentosForcados);
        Assert.Equal(["suave.exe", "telegram.exe"], encerrados);
    }

    [Fact]
    public void Monitor_AppDaStore_IdentificadoPorPacoteMesmoComHostProtegido()
    {
        var sys = new ProcessosSistemaFalso();
        sys.Processos.Add(new(Id(202, "wwahost.exe", pacoteStore: "outro.app.livre_1a2b3c4d5e6f7")));
        sys.Processos.Add(new(Id(203, "wwahost.exe", pacoteStore: null)));
        sys.Processos.Add(new(Id(204, "distracao.exe", pacoteStore: "exemplo.distracao_8xx8rvfyw5nnt")));

        var monitor = new MonitorProcessos(sys);
        var lista = ListaCom("store:exemplo.distracao_8xx8rvfyw5nnt", "wwahost.exe");

        var decisoes = monitor.Verificar(() => new(true, T0.AddMinutes(30), lista));
        Assert.Contains(decisoes, d => d.Processo.Pid == 204 && d.Acao == AcaoProcesso.EncerradoSuave);
        Assert.Contains(decisoes, d => d.Processo.Pid == 202 && d.Acao == AcaoProcesso.IgnoradoProtegido && d.MotivoProtecao == MotivoProtecaoProcesso.HostCompartilhado);
        Assert.Contains(decisoes, d => d.Processo.Pid == 203 && d.Acao == AcaoProcesso.IgnoradoProtegido && d.MotivoProtecao == MotivoProtecaoProcesso.HostCompartilhado);
    }

    [Theory]
    [InlineData("Foco.Servico.exe", 1, SidUsuario, @"C:\Apps\Foco.Servico.exe", MotivoProtecaoProcesso.Foco)]
    [InlineData("Foco.App.exe", 1, SidUsuario, @"C:\Apps\Foco.App.exe", MotivoProtecaoProcesso.Foco)]
    [InlineData("qualquer.exe", 1, SidUsuario, @"C:\Program Files\Foco\qualquer.exe", MotivoProtecaoProcesso.Foco)]
    [InlineData("explorer.exe", 1, SidUsuario, @"C:\Windows\explorer.exe", MotivoProtecaoProcesso.Sistema)]
    [InlineData("lsass.exe", 0, "S-1-5-18", @"C:\Windows\System32\lsass.exe", MotivoProtecaoProcesso.Sistema)]
    [InlineData("distracao.exe", 0, SidUsuario, @"C:\Apps\distracao.exe", MotivoProtecaoProcesso.Sistema)]
    [InlineData("distracao.exe", 1, "S-1-5-18", @"C:\Apps\distracao.exe", MotivoProtecaoProcesso.Sistema)]
    [InlineData("distracao.exe", 1, null, @"C:\Apps\distracao.exe", MotivoProtecaoProcesso.Sistema)]
    [InlineData("msmpeng.exe", 1, SidUsuario, @"C:\ProgramData\Microsoft\Windows Defender\msmpeng.exe", MotivoProtecaoProcesso.Seguranca)]
    [InlineData("smartscreen.exe", 1, SidUsuario, @"C:\Windows\System32\smartscreen.exe", MotivoProtecaoProcesso.Seguranca)]
    [InlineData("taskmgr.exe", 1, SidUsuario, @"C:\Windows\System32\taskmgr.exe", MotivoProtecaoProcesso.Administracao)]
    [InlineData("powershell.exe", 1, SidUsuario, @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", MotivoProtecaoProcesso.Administracao)]
    [InlineData("cmd.exe", 1, SidUsuario, @"C:\Windows\System32\cmd.exe", MotivoProtecaoProcesso.Administracao)]
    [InlineData("regedit.exe", 1, SidUsuario, @"C:\Windows\regedit.exe", MotivoProtecaoProcesso.Administracao)]
    [InlineData("narrator.exe", 1, SidUsuario, @"C:\Windows\System32\narrator.exe", MotivoProtecaoProcesso.Acessibilidade)]
    [InlineData("nvda.exe", 1, SidUsuario, @"C:\Program Files\NVDA\nvda.exe", MotivoProtecaoProcesso.Acessibilidade)]
    [InlineData("osk.exe", 1, SidUsuario, @"C:\Windows\System32\osk.exe", MotivoProtecaoProcesso.Acessibilidade)]
    [InlineData("distracao.exe", 1, SidOutroUsuario, @"C:\Apps\distracao.exe", MotivoProtecaoProcesso.OutroUsuario)]
    [InlineData("distracao.exe", 2, SidUsuario, @"C:\Apps\distracao.exe", MotivoProtecaoProcesso.OutroUsuario)]
    [InlineData("svchost.exe", 1, SidUsuario, @"C:\Windows\System32\svchost.exe", MotivoProtecaoProcesso.HostCompartilhado)]
    [InlineData("applicationframehost.exe", 1, SidUsuario, @"C:\Windows\System32\applicationframehost.exe", MotivoProtecaoProcesso.HostCompartilhado)]
    [InlineData("msedgewebview2.exe", 1, SidUsuario, @"C:\Program Files (x86)\Microsoft\EdgeWebView\msedgewebview2.exe", MotivoProtecaoProcesso.HostCompartilhado)]
    [InlineData("chrome.exe", 1, SidUsuario, @"C:\Program Files\Google\Chrome\Application\chrome.exe", MotivoProtecaoProcesso.Navegador)]
    [InlineData("msedge.exe", 1, SidUsuario, @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", MotivoProtecaoProcesso.Navegador)]
    [InlineData("firefox.exe", 1, SidUsuario, @"C:\Program Files\Mozilla Firefox\firefox.exe", MotivoProtecaoProcesso.Navegador)]
    [InlineData("brave.exe", 1, SidUsuario, @"C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe", MotivoProtecaoProcesso.Navegador)]
    public void Monitor_ProtegeCategoriasCriticas_MesmoSeInseridasNaLista(
        string exe, int sessao, string? sid, string caminho, MotivoProtecaoProcesso motivoEsperado)
    {
        var sys = new ProcessosSistemaFalso();
        sys.Processos.Add(new(Id(500, exe, sessao: sessao, sid: sid, caminho: caminho)));
        var monitor = new MonitorProcessos(sys);

        var decisoes = monitor.Verificar(() => new(true, T0.AddMinutes(30), ListaCom(exe)));
        var d = Assert.Single(decisoes);
        Assert.Equal(AcaoProcesso.IgnoradoProtegido, d.Acao);
        Assert.Equal(motivoEsperado, d.MotivoProtecao);
        Assert.Empty(sys.FechamentosSuaves);
        Assert.Empty(sys.EncerramentosForcados);
    }

    [Fact]
    public void Monitor_ProtegeProprioPid()
    {
        var sys = new ProcessosSistemaFalso { PidAtual = 4242 };
        sys.Processos.Add(new(Id(4242, "custom.exe")));
        var d = Assert.Single(new MonitorProcessos(sys).Verificar(() => new(true, T0.AddMinutes(30), ListaCom("custom.exe"))));
        Assert.Equal(AcaoProcesso.IgnoradoProtegido, d.Acao);
        Assert.Equal(MotivoProtecaoProcesso.Foco, d.MotivoProtecao);
    }

    // ---- Proteção contra perda de dados em editores ----

    [Theory]
    [InlineData("notepad.exe", "notepad.exe", "*Untitled - Notepad", false)]
    [InlineData("notepad.exe", "notepad.exe", "*Sem título - Bloco de Notas", false)]
    [InlineData("notepad.exe", "notepad.exe", "notas.txt - Notepad", false)]
    [InlineData("notepad.exe", @"C:\Windows\System32\notepad.exe C:\docs\aula.txt", "Untitled - Notepad", false)]
    [InlineData("notepad.exe", "notepad.exe", "Untitled - Notepad", true)]
    [InlineData("code.exe", "\"C:\\Program Files\\Microsoft VS Code\\Code.exe\" C:\\repo", "Program.cs - Visual Studio Code", false)]
    [InlineData("winword.exe", "winword.exe", "Documento1 - Word", false)]
    public void Monitor_NaoForceEncerramentoDeEditoresComDocumentosAbertos(
        string exe, string linhaCmd, string titulo, bool dialogo)
    {
        var sys = new ProcessosSistemaFalso();
        sys.Processos.Add(new(Id(600, exe), linhaCmd, titulo, dialogo));
        var monitor = new MonitorProcessos(sys);

        var d = Assert.Single(monitor.Verificar(() => new(true, T0.AddMinutes(30), ListaCom(exe))));
        Assert.Equal(AcaoProcesso.IgnoradoEditorComDocumentoAberto, d.Acao);
        Assert.Empty(sys.FechamentosSuaves);
        Assert.Empty(sys.EncerramentosForcados);
    }

    [Fact]
    public void Monitor_EditorVazio_FechaSuaveENuncaForcaEncerramentoMesmoSeRecusar()
    {
        var sys = new ProcessosSistemaFalso();
        sys.Processos.Add(new(Id(601, "notepad.exe"), @"C:\Windows\System32\notepad.exe", "Untitled - Notepad"));
        sys.AoFecharSuave = (_, _) => ResultadoFechamentoSuave.TemDocumentoAberto;
        var monitor = new MonitorProcessos(sys);

        var d = Assert.Single(monitor.Verificar(() => new(true, T0.AddMinutes(30), ListaCom("notepad.exe"))));
        Assert.Equal(AcaoProcesso.IgnoradoEditorComDocumentoAberto, d.Acao);
        Assert.Empty(sys.EncerramentosForcados);

        // Quando o editor vazio responde ao fechamento suave, encerra sem TerminateProcess.
        sys.AoFecharSuave = (_, _) => ResultadoFechamentoSuave.Fechou;
        var d2 = Assert.Single(monitor.Verificar(() => new(true, T0.AddMinutes(30), ListaCom("notepad.exe"))));
        Assert.Equal(AcaoProcesso.EncerradoSuave, d2.Acao);
        Assert.Empty(sys.EncerramentosForcados);
    }

    // ---- Revalidação de sessão e identidade antes da ação ----

    [Fact]
    public void Monitor_RevalidaSessaoEIdentidadeAntesDaAcao()
    {
        // Caso 1: PID reutilizado entre Listar e Revalidar
        var sys1 = new ProcessosSistemaFalso();
        sys1.Processos.Add(new(Id(700, "telegram.exe")));
        sys1.AoRevalidar = pid => new IdentidadeProcesso(pid, T0, "outro.exe", @"C:\Apps\outro.exe", null, 1, SidUsuario, false);
        var d1 = Assert.Single(new MonitorProcessos(sys1).Verificar(() => new(true, T0.AddMinutes(30), ListaCom("telegram.exe"))));
        Assert.Equal(AcaoProcesso.IgnoradoIdentidadeAlterada, d1.Acao);
        Assert.Empty(sys1.FechamentosSuaves);
        Assert.Empty(sys1.EncerramentosForcados);

        // Caso 2: Bloqueio termina entre Listar e ação
        var sys2 = new ProcessosSistemaFalso();
        sys2.Processos.Add(new(Id(701, "telegram.exe")));
        var ativo = true;
        sys2.AntesDeListar = () => ativo = false;
        var d2 = Assert.Single(new MonitorProcessos(sys2).Verificar(() => new(ativo, T0.AddMinutes(30), ListaCom("telegram.exe"))));
        Assert.Equal(AcaoProcesso.IgnoradoForaDoBloqueio, d2.Acao);
        Assert.Empty(sys2.FechamentosSuaves);
        Assert.Empty(sys2.EncerramentosForcados);

        // Caso 3: Identidade muda entre fechamento suave e encerramento forçado
        var sys3 = new ProcessosSistemaFalso();
        sys3.Processos.Add(new(Id(702, "jogo.exe")));
        int rev = 0;
        sys3.AoRevalidar = pid => ++rev == 1 ? Id(pid, "jogo.exe") : Id(pid, "outro.exe");
        sys3.AoFecharSuave = (_, _) => ResultadoFechamentoSuave.AindaAberto;
        var d3 = Assert.Single(new MonitorProcessos(sys3).Verificar(() => new(true, T0.AddMinutes(30), ListaCom("jogo.exe"))));
        Assert.Equal(AcaoProcesso.IgnoradoIdentidadeAlterada, d3.Acao);
        Assert.Empty(sys3.EncerramentosForcados);
    }

    // ---- MotorServico: sessão manual, janela agendada, sobreposição, R3/R4 e pipe ----

    [Fact]
    public void Motor_EncerraProcessoEmSessaoManual_JanelaAgendada_ESobreposicao_ENotificaNoStatus()
    {
        var sys = new ProcessosSistemaFalso();
        var log = new List<string>();
        var rede = new RedeFalsa { Hora = T0 };
        var motor = new MotorServico(_pasta,
            new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { }),
            new Relogios(new MonotonicoFalso(TimeSpan.Zero), new SistemaFalso { AgoraUtc = T0 }, rede),
            Limites.Producao, () => ListaPadrao.Carregar(false), log.Add, null, new MonitorProcessos(sys));

        // Fora do bloqueio (R4): não encerra
        sys.Processos.Add(new(Id(800, "telegram.exe")));
        motor.MonitorarProcessos();
        Assert.Empty(sys.FechamentosSuaves);
        Assert.Null(motor.Status().UltimoBloqueioApp);

        // Sessão manual (30 min): encerra e grava UltimoBloqueioApp
        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(30)).Aceita);
        motor.MonitorarProcessos();
        Assert.Single(sys.FechamentosSuaves);
        var st1 = motor.Status();
        Assert.NotNull(st1.UltimoBloqueioApp);
        Assert.Equal("telegram.exe", st1.UltimoBloqueioApp!.Aplicativo);
        Assert.Equal(st1.FimUtc, st1.UltimoBloqueioApp.FimUtc);
        Assert.Contains(log, l => l.Contains("telegram.exe encerrado"));

        // Adição ativa durante sessão (R3): vale imediatamente no ciclo seguinte
        Assert.True(motor.AdicionarALista(ItemLista.Criar(TipoItem.ProcessoWindows, "distracao-nova.exe")!).Aceita);
        sys.Processos.Clear();
        sys.Processos.Add(new(Id(801, "distracao-nova.exe")));
        motor.MonitorarProcessos();
        Assert.Equal(2, sys.FechamentosSuaves.Count);

        // Remoção de processo durante sessão é recusada (R3)
        Assert.False(motor.SalvarLista(motor.LerLista().SemProcesso("telegram.exe")).Aceita);

        // Sobreposição (H4): janela agendada que termina depois da sessão manual -> FimUtc do aviso usa o fim mais tardio
        var localInicio = TimeZoneInfo.ConvertTime(T0, TimeZoneInfo.Local);
        var diaIso = ((int)localInicio.DayOfWeek + 6) % 7 + 1;
        var iniStr = localInicio.ToString("HH:mm");
        var fimStr = localInicio.AddHours(3).ToString("HH:mm");
        Assert.Null(motor.AlterarAgenda([new Horario([diaIso], iniStr, fimStr, true)]));
        sys.Processos.Clear();
        sys.Processos.Add(new(Id(802, "telegram.exe")));
        motor.MonitorarProcessos();
        var stSobreposicao = motor.Status();
        Assert.Equal(stSobreposicao.FimUtc, stSobreposicao.UltimoBloqueioApp!.FimUtc);
    }

    [Fact]
    public void W07_Pipe_StatusExpoeUltimoBloqueioApp_ESemControleArbitrarioDeProcessos()
    {
        var sys = new ProcessosSistemaFalso();
        sys.Processos.Add(new(Id(850, "telegram.exe")));
        var motor = new MotorServico(_pasta,
            new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { }),
            new Relogios(new MonotonicoFalso(TimeSpan.Zero), new SistemaFalso { AgoraUtc = T0 }, new RedeFalsa { Hora = T0 }),
            Limites.Producao, () => ListaPadrao.Carregar(false), _ => { }, null, new MonitorProcessos(sys));
        var proc = new ProcessadorComandos(motor);

        var statusAntes = JsonDocument.Parse(proc.Executar("{\"cmd\":\"status\"}")).RootElement;
        Assert.True(statusAntes.GetProperty("status").TryGetProperty("ultimoBloqueioApp", out _));

        // Nenhum comando arbitrário de processo é aceito pelo pipe
        foreach (var cmd in new[] { "encerrar-processo", "matar-pid", "fechar-app", "listar-processos" })
        {
            var resp = JsonDocument.Parse(proc.Executar(JsonSerializer.Serialize(new { cmd, pid = 850 }))).RootElement;
            Assert.False(resp.GetProperty("ok").GetBoolean());
            Assert.Equal("comando_desconhecido", resp.GetProperty("erro").GetString());
        }

        motor.IniciarSessao(TimeSpan.FromMinutes(30));
        motor.MonitorarProcessos();
        var statusDepois = JsonDocument.Parse(proc.Executar("{\"cmd\":\"status\"}")).RootElement.GetProperty("status");
        var ultimo = statusDepois.GetProperty("ultimoBloqueioApp");
        Assert.Equal("telegram.exe", ultimo.GetProperty("aplicativo").GetString());
        Assert.True(ultimo.GetProperty("sequencia").GetInt64() >= 1);
    }

    [Fact]
    public void W07_Trabalhador_IntervaloProcessos_Ate3Segundos()
    {
        var campo = typeof(Trabalhador).GetField("IntervaloProcessos", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        Assert.NotNull(campo);
        var intervalo = Assert.IsType<TimeSpan>(campo!.GetValue(null));
        Assert.True(intervalo > TimeSpan.Zero && intervalo <= TimeSpan.FromSeconds(2));
    }

    // ---- ViewModels: AvisoBloqueio e ListaViewModel com processos ----

    [Fact]
    public void AvisoBloqueioViewModel_MostraBloqueadoAteHHMM_ENaoRepeteNemMostraEventoAntigoInicial()
    {
        var utcMenos3 = TimeZoneInfo.CreateCustomTimeZone("teste", TimeSpan.FromHours(-3), "teste", "teste");
        var agora = T0;
        var vm = new AvisoBloqueioViewModel(() => agora, utcMenos3);

        // Evento antigo (> 10 s) já presente na inicialização não dispara popup obsoleto
        vm.Processar(new AvisoBloqueioApp(1, "telegram.exe", T0.AddMinutes(30), T0.AddSeconds(-30)));
        Assert.False(vm.Visivel);

        // Novo evento dispara com "Bloqueado até HH:MM" no fuso local (10:30 UTC = 07:30 UTC-3)
        int notificacoes = 0;
        vm.AoNotificar += _ => notificacoes++;
        var ev2 = new AvisoBloqueioApp(2, "notepad.exe", T0.AddMinutes(30), T0);
        vm.Processar(ev2);
        Assert.True(vm.Visivel);
        Assert.Equal("Bloqueado até 07:30", vm.Titulo);
        Assert.Contains("notepad.exe", vm.Detalhe);
        Assert.Equal(1, notificacoes);

        // Mesma sequência não re-notifica
        vm.Processar(ev2);
        Assert.Equal(1, notificacoes);

        vm.Dispensar();
        Assert.False(vm.Visivel);
    }

    [Fact]
    public async Task ListaViewModel_AdicionaERemoveAppRespeitandoR3R4EProtecoes()
    {
        var utcMenos3 = TimeZoneInfo.CreateCustomTimeZone("teste", TimeSpan.FromHours(-3), "teste", "teste");
        var c = new ClienteFalso();
        var s = new StatusViewModel(c, new MonotonicoFalso(TimeSpan.Zero), utcMenos3);
        await s.AtualizarAsync();
        var l = new ListaViewModel(c, s, utcMenos3);
        await l.CarregarAsync();

        // Exibe processos da lista padrão
        Assert.Contains(l.Grupos, g => g.ProcessosLista.Contains("telegram.exe"));

        // Recusa processo protegido
        l.AdicionarComoApp = true;
        Assert.False(await l.AdicionarAsync("chrome.exe"));
        Assert.Contains("protegido", l.Erro);

        // Aceita app válido
        Assert.True(await l.AdicionarAsync("Jogo.exe"));
        Assert.Contains("adicionar:ProcessoWindows:jogo.exe", c.Chamadas);

        // Fora da sessão, permite remover processo
        Assert.True(await l.RemoverProcessoAsync("telegram.exe"));
        Assert.False(c.UltimaListaSalva!.BloqueiaProcesso("telegram.exe"));

        // Durante sessão, recusa remover processo (R3)
        c.Status = new(true, 1800, T0.AddMinutes(30), false, false);
        await s.AtualizarAsync();
        Assert.False(await l.RemoverProcessoAsync("telegram.exe"));
        Assert.Contains("travada", l.Erro);
    }
}

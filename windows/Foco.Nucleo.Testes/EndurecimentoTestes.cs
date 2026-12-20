using System.Security.AccessControl;
using System.Security.Principal;
using Foco.Nucleo;
using Foco.Nucleo.Testes.Falsos;
using Foco.Servico;

namespace Foco.Nucleo.Testes;

/// <summary>
/// W08 (testes unitários): SDDL do serviço, ACL do hosts, planejamento e manifesto atômico de endurecimento,
/// recuperação de manifesto residual, falha parcial, integração com MotorServico (H4), vigia e guardas locais.
/// </summary>
public class EndurecimentoTestes : IDisposable
{
    private const string SddlServicoOriginalExemplo =
        "D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWLOCRRC;;;IU)(A;;CCLCSWLOCRRC;;;SU)S:(AU;FA;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;WD)";
    private const string HostsOriginal = "127.0.0.1 localhost\r\n";

    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "foco-w08-" + Guid.NewGuid().ToString("N"));
    private readonly string _hosts;
    private readonly MonotonicoFalso _mono = new(TimeSpan.FromHours(1));
    private readonly SistemaFalso _sistema = new() { AgoraUtc = T0 };
    private readonly RedeFalsa _rede = new() { Hora = T0 };
    private readonly List<string> _log = [];

    public EndurecimentoTestes()
    {
        Directory.CreateDirectory(_pasta);
        _hosts = Path.Combine(_pasta, "hosts");
        File.WriteAllBytes(_hosts, System.Text.Encoding.Latin1.GetBytes(HostsOriginal));
    }

    public void Dispose()
    {
        try { Directory.Delete(_pasta, true); } catch { }
    }

    [Fact]
    public void W08_ConfigServico_ProducaoEDev_NomesServicoETarefaVigiaSeparados()
    {
        Assert.Equal("FocoServico", ConfigServico.Producao.NomeServico);
        Assert.Equal("FocoServicoDev", ConfigServico.Dev.NomeServico);
        Assert.NotEqual(ConfigServico.Producao.NomeServico, ConfigServico.Dev.NomeServico);
        Assert.Equal("FocoVigia", ConfigServico.Producao.NomeTarefaVigia);
        Assert.Equal("FocoVigiaDev", ConfigServico.Dev.NomeTarefaVigia);
        Assert.NotEqual(ConfigServico.Producao.NomeTarefaVigia, ConfigServico.Dev.NomeTarefaVigia);
    }

    [Fact]
    public void W08_SddlServicoEndurecido_NegaStopDeleteWriteDacParaAdminsEUsuarios_MantemSystemTotal()
    {
        var endurecido = MontadorEndurecimento.SddlServicoEndurecido(SddlServicoOriginalExemplo);

        Assert.StartsWith("D:P", endurecido);
        Assert.EndsWith("S:(AU;FA;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;WD)", endurecido);
        Assert.True(MontadorEndurecimento.EhSddlServicoEndurecido(endurecido));
        Assert.False(MontadorEndurecimento.EhSddlServicoEndurecido(SddlServicoOriginalExemplo));

        // DACL protegida: apenas SY mantém WP (stop), SD (delete), WD (write_dac), WO (write_owner) e DC (change_config);
        // nunca incluir Deny para BA/AU/WD/SY porque o token de LocalSystem contém BA e AU.
        Assert.Contains("(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)", endurecido);
        Assert.Contains("(A;;CCLCSWRPLOCRRC;;;BA)", endurecido);
        foreach (var sid in new[] { "BA", "BU", "AU", "IU", "SU" })
            Assert.DoesNotContain($";;;{sid})", endurecido.Replace($"(A;;CCLCSWRPLOCRRC;;;{sid})", "").Replace($"(A;;CCLCSWLOCRRC;;;{sid})", ""));
        Assert.DoesNotContain("(D;", endurecido);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("O:SYG:SY")]
    public void W08_SddlServicoEndurecido_EntradaSemDacl_LancaExcecao(string sddlInvalido)
    {
        Assert.Throws<ArgumentException>(() => MontadorEndurecimento.SddlServicoEndurecido(sddlInvalido));
    }

    [Fact]
    public void W08_EndurecimentoHosts_CriarSeguranca_NegaEscritaParaAdminsEUsuarios_MantemLeituraESystem()
    {
        var seg = EndurecimentoHosts.CriarSeguranca();
        Assert.True(seg.AreAccessRulesProtected);
        Assert.True(EndurecimentoHosts.EhSegurancaEndurecida(seg));

        var regras = seg.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
        var sistema = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var usuarios = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        var autenticados = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);
        var interativos = new SecurityIdentifier(WellKnownSidType.InteractiveSid, null);

        Assert.DoesNotContain(regras, r => r.AccessControlType == AccessControlType.Deny);

        var allowSy = regras.Single(r => r.IdentityReference.Equals(sistema) && r.AccessControlType == AccessControlType.Allow);
        Assert.True(allowSy.FileSystemRights.HasFlag(FileSystemRights.FullControl));

        foreach (var sid in new[] { admins, usuarios, autenticados, interativos })
        {
            var allow = regras.Single(r => r.IdentityReference.Equals(sid) && r.AccessControlType == AccessControlType.Allow);
            Assert.True(allow.FileSystemRights.HasFlag(FileSystemRights.ReadAndExecute));
            Assert.Equal(0, (int)(allow.FileSystemRights & EndurecimentoHosts.DireitosRestritosAoSystem));
        }
    }

    private static readonly object TravaEnvActions = new();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("false")]
    [InlineData("TRUE ")]
    [InlineData("1")]
    public void W08_Guardas_RecusamOperacoesReaisForaDoServicoOuActions(string? githubActions)
    {
        lock (TravaEnvActions)
        {
            var anterior = Environment.GetEnvironmentVariable("GITHUB_ACTIONS");
            try
            {
                Environment.SetEnvironmentVariable("GITHUB_ACTIONS", githubActions);
                Assert.Throws<InvalidOperationException>(() => new SistemaEndurecimentoWindows());
                Assert.Throws<InvalidOperationException>(() => new AcoesVigiaWindows());
                Assert.Throws<InvalidOperationException>(() => VigiaServico.Executar(ConfigServico.Dev));
            }
            finally
            {
                Environment.SetEnvironmentVariable("GITHUB_ACTIONS", anterior);
            }
        }
    }

    [Theory]
    [InlineData("OutroServico")]
    [InlineData("WinDefend")]
    [InlineData("")]
    public void W08_ValidacaoNomes_RecusaServicosOuTarefasForaDoEscopo(string nomeInvalido)
    {
        Assert.Throws<InvalidOperationException>(() => MontadorEndurecimento.ValidarNomeServicoPermitido(nomeInvalido));
        Assert.Throws<InvalidOperationException>(() => MontadorEndurecimento.ValidarNomeTarefaVigiaPermitido(nomeInvalido));
    }

    [Fact]
    public void W08_AplicadorEndurecimento_AplicarReaplicarEReverter_RestauraEstadoOriginalExato()
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)(A;;FA;;;SY)");
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var aplicador = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);

        var r1 = aplicador.Aplicar();
        Assert.True(r1.Alterou);
        Assert.Equal(0, r1.Erros);
        Assert.True(File.Exists(manifesto));
        Assert.True(MontadorEndurecimento.EhSddlServicoEndurecido(falso.SddlServico));
        Assert.True(falso.HostsEndurecido);
        Assert.True(falso.SafeBootAtivo);
        Assert.Equal("FocoServicoDev", falso.NomeSafeBoot);
        Assert.True(falso.TarefaVigiaAtiva);
        Assert.Equal("FocoVigiaDev", falso.NomeTarefaVigia);

        // Adulteração forçada durante a sessão -> nova chamada a Aplicar reaplica tudo sem perder o original
        falso.SddlServico = SddlServicoOriginalExemplo;
        falso.HostsEndurecido = false;
        falso.SddlHosts = "D:(A;;FA;;;BA)";
        falso.SafeBootAtivo = false;
        falso.TarefaVigiaAtiva = false;

        var r2 = aplicador.Aplicar();
        Assert.True(r2.Alterou);
        Assert.Equal(0, r2.Erros);
        Assert.True(MontadorEndurecimento.EhSddlServicoEndurecido(falso.SddlServico));
        Assert.True(falso.HostsEndurecido);
        Assert.True(falso.SafeBootAtivo);
        Assert.True(falso.TarefaVigiaAtiva);

        // Reversão fora da sessão -> tudo volta exatamente ao estado original e manifesto some
        var rev = aplicador.Reverter();
        Assert.True(rev.Alterou);
        Assert.Equal(0, rev.Erros);
        Assert.Equal(SddlServicoOriginalExemplo, falso.SddlServico);
        Assert.False(falso.HostsEndurecido);
        Assert.Equal("D:AI(A;;FA;;;BA)(A;;FA;;;SY)", falso.SddlHosts);
        Assert.False(falso.SafeBootAtivo);
        Assert.False(falso.TarefaVigiaAtiva);
        Assert.False(File.Exists(manifesto));
    }

    [Fact]
    public void W08_AplicadorEndurecimento_FalhaParcialNaReversao_PreservaPendenciasERetenta()
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)(A;;FA;;;SY)");
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var aplicador = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);

        Assert.Equal(0, aplicador.Aplicar().Erros);

        falso.FalharAoRestaurarSddlServico = true;
        var rev1 = aplicador.Reverter();
        Assert.True(rev1.Erros > 0);
        Assert.False(falso.HostsEndurecido);
        Assert.False(falso.SafeBootAtivo);
        Assert.True(falso.TarefaVigiaAtiva);
        Assert.True(File.Exists(manifesto));

        falso.FalharAoRestaurarSddlServico = false;
        var rev2 = aplicador.Reverter();
        Assert.Equal(0, rev2.Erros);
        Assert.Equal(SddlServicoOriginalExemplo, falso.SddlServico);
        Assert.False(falso.TarefaVigiaAtiva);
        Assert.False(File.Exists(manifesto));
    }

    [Fact]
    public async Task W08_Recuperacao_DoisLeitoresDoMesmoManifestoNaoGravamJuntos()
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:(A;;FA;;;SY)");
        var caminho = Path.Combine(_pasta, "m.json");
        AplicadorEndurecimento Novo() => new(caminho, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso)
            { TimeoutTravaCoordenacao = TimeSpan.FromMilliseconds(150) };
        var a = Novo();
        var b = Novo();
        Assert.Equal(0, a.Aplicar().Erros);
        using var liberar = new ManualResetEventSlim();
        var iniciou = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var escritas = 0;
        falso.AntesDeGravarServico = () =>
        {
            if (Interlocked.Increment(ref escritas) != 1) return;
            iniciou.SetResult();
            liberar.Wait(TimeSpan.FromSeconds(10));
        };
        var primeiro = Task.Run(() => a.Reverter());
        try
        {
            await iniciou.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var segundo = b.Reverter();
            Assert.Equal(1, Volatile.Read(ref escritas));
            Assert.True(segundo.Erros > 0);
            Assert.True(File.Exists(caminho));
            Assert.True(File.Exists(Path.Combine(_pasta, "m.backup.json")));
        }
        finally
        {
            liberar.Set();
            await primeiro;
        }
        Assert.Equal(0, (await primeiro).Erros);
        Assert.Equal(0, b.Reverter().Erros);
        Assert.Equal(SddlServicoOriginalExemplo, falso.SddlServico);
        Assert.False(b.TemPendenciasDeLimpeza());
    }

    [Fact]
    public void W08_Recuperacao_CondicoesPersistem()
    {
        const string servico = "O:SYD:(XA;;RP;;;BA;(@User.Department == \"TI\"))(A;;GA;;;SY)";
        const string hosts = "D:(XA;;FW;;;BA;(@User.Department == \"TI\"))(A;;FA;;;SY)";
        var falso = new SistemaEndurecimentoFalso(servico, hosts);
        var arquivo = Path.Combine(_pasta, "manifesto.json");
        AplicadorEndurecimento Novo() => new(arquivo, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        Assert.Equal(0, Novo().Aplicar().Erros);
        Assert.Equal(0, Novo().Reverter().Erros);
        Assert.Equal(servico, falso.SddlServico);
        Assert.Equal(hosts, falso.SddlHosts);
        Assert.False(File.Exists(arquivo + ".corrompido"));
        Assert.True(EndurecimentoHosts.SddlEquivalente(hosts, hosts));
        Assert.False(EndurecimentoHosts.SddlEquivalente(hosts, hosts.Replace("TI", "RH")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void W08_Recuperacao_ReleituraDivergente(bool arquivo)
    {
        const string servico = "O:SYD:(A;;GA;;;SY)(A;CIIO;RP;;;BA)";
        const string hosts = "D:(A;;FW;;;BA)(D;;FW;;;BA)(A;;FA;;;SY)";
        var falso = new SistemaEndurecimentoFalso(servico, hosts);
        var caminho = Path.Combine(_pasta, "manifesto.json");
        var end = new AplicadorEndurecimento(caminho, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        Assert.Equal(0, end.Aplicar().Erros);
        if (arquivo) falso.SddlHostsParcialNaReversao = "D:(D;;FW;;;BA)(A;;FW;;;BA)(A;;FA;;;SY)";
        else falso.SddlServicoParcialNaReversao = servico.Replace("CIIO", "CI");
        Assert.True(end.Reverter().Erros > 0);
        Assert.True(File.Exists(caminho));
        falso.SddlHostsParcialNaReversao = falso.SddlServicoParcialNaReversao = null;
        Assert.Equal(0, end.Reverter().Erros);
        Assert.Equal(hosts, falso.SddlHosts);
        Assert.Equal(servico, falso.SddlServico);
        Assert.True(MontadorEndurecimento.SddlServicoEquivalente(servico, servico.Replace("BA", "S-1-5-32-544")));
    }

    [Fact]
    public void W08_Recuperacao_NaoRepeteCallback()
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:(A;;FA;;;SY)")
        {
            AoAplicarAclHosts = () => throw new IOException("E/S simulada")
        };
        var end = new AplicadorEndurecimento(Path.Combine(_pasta, "m.json"), ConfigServico.Dev,
            @"C:\Foco\Foco.Servico.exe", falso, _log.Add) { TimeoutTravaCoordenacao = TimeSpan.FromMilliseconds(150) };
        Assert.True(end.Aplicar().Erros > 0);
        Assert.Equal(1, falso.ChamadasAplicarAclHosts);
        falso.AoAplicarAclHosts = null;
        Assert.Equal(0, end.Aplicar().Erros);
        Assert.Equal(0, end.Reverter().Erros);
    }

    [Fact]
    public void W08_MotorServico_Recuperacao_HostsIndisponivel()
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)");
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var end = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        var motor = new MotorServico(
            _pasta,
            new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { }),
            new Relogios(_mono, _sistema, _rede),
            Limites.Producao,
            () => ListaPadrao.Carregar(false),
            _log.Add,
            endurecimento: end);

        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(10)).Aceita);
        _mono.Avancar(TimeSpan.FromMinutes(11));
        _rede.Hora = _rede.Hora.Value.AddMinutes(11);
        using (File.Open(_hosts, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            motor.Tick();
            Assert.True(falso.TarefaVigiaAtiva);
        }
        motor.Tick();
        Assert.False(falso.TarefaVigiaAtiva);
        Assert.False(File.Exists(manifesto));
    }

    [Fact]
    public void W08_MotorServico_ProducaoAplicaEReverteW08ComR4()
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)");
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var end = new AplicadorEndurecimento(manifesto, ConfigServico.Producao, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        var motor = new MotorServico(
            _pasta,
            new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { }),
            new Relogios(_mono, _sistema, _rede),
            Limites.Producao,
            () => ListaPadrao.Carregar(false),
            _log.Add,
            endurecimento: end);

        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(10)).Aceita);
        Assert.True(MontadorEndurecimento.EhSddlServicoEndurecido(falso.SddlServico));
        Assert.True(falso.HostsEndurecido);
        Assert.True(falso.SafeBootAtivo);
        Assert.True(falso.TarefaVigiaAtiva);
        Assert.True(File.Exists(manifesto));

        _mono.Avancar(TimeSpan.FromMinutes(11));
        _rede.Hora = _rede.Hora!.Value.AddMinutes(11);
        motor.Tick();

        Assert.False(motor.Status().Ativa);
        Assert.Equal(SddlServicoOriginalExemplo, falso.SddlServico);
        Assert.False(falso.HostsEndurecido);
        Assert.False(falso.SafeBootAtivo);
        Assert.False(falso.TarefaVigiaAtiva);
        Assert.False(File.Exists(manifesto));
        Assert.False(File.Exists(Path.Combine(_pasta, "endurecimento-manifesto.backup.json")));
        Assert.False(end.TemPendenciasDeLimpeza());
    }

    [Fact]
    public void W08_RecuperacaoOffline_ReverteEndurecimentoAposExpiracao()
    {
        var boot = Guid.NewGuid();
        var cfg = ConfigServico.Producao with { PastaDados = _pasta };
        var repoSessao = new RepositorioSessao(cfg.ArquivoSessao);
        repoSessao.Salvar(new(T0, T0.AddMinutes(5), 300, T0) { Marca = new(boot, 1000) });

        var hosts = new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { });
        hosts.Aplicar(["example.org"]);
        var dns = new Foco.Servico.Dns.AplicadorDnsRede(
            Path.Combine(_pasta, "dns-manifesto.json"), cfg, "simulado.exe", new SemRedeFalso(),
            caminhoCoordenacao: Path.Combine(_pasta, "coord", "dns-coordenacao.json"));

        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)(A;;FA;;;SY)");
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var end = new AplicadorEndurecimento(manifesto, cfg, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        Assert.Equal(0, end.Aplicar().Erros);
        Assert.True(end.TemPendenciasDeLimpeza());

        var resultado = RecuperacaoOffline.ConferirOuReparar(_pasta, true, () => true, hosts, dns, new(boot, 301000), end);

        Assert.Equal(0, resultado);
        Assert.Equal(HostsOriginal, System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(_hosts)));
        Assert.Equal(SddlServicoOriginalExemplo, falso.SddlServico);
        Assert.False(falso.HostsEndurecido);
        Assert.False(falso.SafeBootAtivo);
        Assert.False(falso.TarefaVigiaAtiva);
        Assert.False(File.Exists(manifesto));
        Assert.False(end.TemPendenciasDeLimpeza());
    }

    private sealed class SemRedeFalso : Foco.Servico.Dns.ISistemaDnsRede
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

    [Fact]
    public void W08_MotorServico_SobreposicaoSessaoEAgendaH4_MantemEndurecimentoAteFimDeAmbos()
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)");
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var end = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        var motor = new MotorServico(
            _pasta,
            new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { }),
            new Relogios(_mono, _sistema, _rede),
            Limites.Producao,
            () => ListaPadrao.Carregar(false),
            _log.Add,
            endurecimento: end);

        // Domingo 21:55 UTC (usando fuso local no Agenda; configuramos todos os dias para cobrir o horário local)
        var agoraLocal = _rede.Hora!.Value.ToLocalTime();
        var inicioJanela = agoraLocal.AddMinutes(5).ToString("HH:mm");
        var fimJanela = agoraLocal.AddMinutes(40).ToString("HH:mm");
        Assert.Null(motor.AlterarAgenda([new Horario([1, 2, 3, 4, 5, 6, 7], inicioJanela, fimJanela, true)]));
        Assert.False(falso.SafeBootAtivo);

        // Inicia sessão manual de 10 min; aos 5 min entra a janela agendada (sobreposição H4)
        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(10)).Aceita);
        Assert.True(MontadorEndurecimento.EhSddlServicoEndurecido(falso.SddlServico));
        Assert.True(falso.HostsEndurecido);
        Assert.True(falso.SafeBootAtivo);
        Assert.True(falso.TarefaVigiaAtiva);

        _mono.Avancar(TimeSpan.FromMinutes(11));
        _rede.Hora = _rede.Hora.Value.AddMinutes(11);
        motor.Tick();
        // Sessão manual acabou, mas a janela agendada segue ativa -> endurecimento CONTINUA ativo
        Assert.True(motor.Status().Ativa);
        Assert.True(motor.Status().SoAgenda);
        Assert.True(MontadorEndurecimento.EhSddlServicoEndurecido(falso.SddlServico));
        Assert.True(falso.HostsEndurecido);
        Assert.True(falso.SafeBootAtivo);
        Assert.True(falso.TarefaVigiaAtiva);

        // Termina também a janela agendada -> hosts volta ao original e todas as proteções são revertidas
        _mono.Avancar(TimeSpan.FromMinutes(35));
        _rede.Hora = _rede.Hora.Value.AddMinutes(35);
        motor.Tick();
        Assert.False(motor.Status().Ativa);
        Assert.Equal(HostsOriginal, System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(_hosts)));
        Assert.Equal(SddlServicoOriginalExemplo, falso.SddlServico);
        Assert.False(falso.HostsEndurecido);
        Assert.False(falso.SafeBootAtivo);
        Assert.False(falso.TarefaVigiaAtiva);
        Assert.False(File.Exists(manifesto));
    }

    [Fact]
    public void W08_MotorServico_RecuperacaoDeManifestoResidualForaDaSessao_LimpaTudo()
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)");
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var end1 = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        Assert.Equal(0, end1.Aplicar().Erros);
        Assert.True(File.Exists(manifesto));

        // Novo MotorServico sem sessão ativa encontra manifesto residual no reinício -> reverte tudo (R4)
        var end2 = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        var motor = new MotorServico(
            _pasta,
            new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Dev), () => { }),
            new Relogios(_mono, _sistema, _rede),
            Limites.Dev,
            () => ListaPadrao.Carregar(true),
            _log.Add,
            endurecimento: end2);

        motor.Tick();
        Assert.Equal(SddlServicoOriginalExemplo, falso.SddlServico);
        Assert.False(falso.HostsEndurecido);
        Assert.False(falso.SafeBootAtivo);
        Assert.False(falso.TarefaVigiaAtiva);
        Assert.False(File.Exists(manifesto));
    }

    [Fact]
    public void W08_VigiaServico_ReinstalaOuReligaApenasComBloqueioAtivo()
    {
        var acoes = new AcoesVigiaFalsas { ServicoExiste = false, ServicoRodando = false };
        var cfg = ConfigServico.Dev with { PastaDados = _pasta };
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)");
        var hosts = new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Dev), () => { });

        // Fora de bloqueio: não reinstala nem religa
        var rFora = VigiaServico.Executar(cfg, @"C:\Foco\Foco.Servico.exe", acoes, falso, hosts,
            new Relogios(_mono, _sistema, _rede));
        Assert.False(rFora.Agiu);
        Assert.False(acoes.Reinstalado);
        Assert.False(acoes.Iniciado);

        // Sessão ativa no disco + serviço deletado -> reinstala e inicia
        var sessao = Sessao.Iniciar(TimeSpan.FromMinutes(3), new Relogios(_mono, _sistema, _rede), Limites.Dev).Sessao!;
        new RepositorioSessao(Path.Combine(_pasta, "sessao.json")).Salvar(sessao.GerarEstado());

        var rAtivo = VigiaServico.Executar(cfg, @"C:\Foco\Foco.Servico.exe", acoes, falso, hosts,
            new Relogios(_mono, _sistema, _rede));
        Assert.True(rAtivo.Agiu);
        Assert.True(acoes.Reinstalado);
        Assert.True(acoes.Iniciado);
    }

    [Fact]
    public void W08_AplicadorEndurecimento_ManifestoCorrompido_VaiParaQuarentenaESegueLimpezaSegura()
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)")
        {
            SafeBootAtivo = true,
            TarefaVigiaAtiva = true
        };
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        File.WriteAllText(manifesto, "{ json invalido");

        var aplicador = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        var rev = aplicador.Reverter();

        Assert.True(rev.Alterou);
        Assert.Equal(0, rev.Erros);
        Assert.False(File.Exists(manifesto));
        Assert.True(File.Exists(manifesto + ".corrompido"));
        Assert.False(falso.SafeBootAtivo);
        Assert.False(falso.TarefaVigiaAtiva);
    }

    [Fact]
    public void W08_MotorServico_TickReaplicaHostsEEndurecimentoSeAdulteradosDuranteSessao()
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)");
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var end = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        var motor = new MotorServico(
            _pasta,
            new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Dev), () => { }),
            new Relogios(_mono, _sistema, _rede),
            Limites.Dev,
            () => ListaPadrao.Carregar(true),
            _log.Add,
            endurecimento: end);

        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(3)).Aceita);

        // Simula alteração forçada como SYSTEM no hosts e em todas as camadas de endurecimento
        File.WriteAllBytes(_hosts, System.Text.Encoding.Latin1.GetBytes(HostsOriginal));
        falso.SddlServico = SddlServicoOriginalExemplo;
        falso.HostsEndurecido = false;
        falso.SafeBootAtivo = false;
        falso.TarefaVigiaAtiva = false;

        _mono.Avancar(TimeSpan.FromSeconds(5));
        motor.Tick();

        Assert.Contains("0.0.0.0", System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(_hosts)));
        Assert.True(MontadorEndurecimento.EhSddlServicoEndurecido(falso.SddlServico));
        Assert.True(falso.HostsEndurecido);
        Assert.True(falso.SafeBootAtivo);
        Assert.True(falso.TarefaVigiaAtiva);
    }

    [Fact]
    public void W08_MotorServico_FalhaNoEndurecimento_NaoImpedeBloqueioDeHosts()
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)")
        {
            FalharAoAplicarSddlServico = true
        };
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var end = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        var motor = new MotorServico(
            _pasta,
            new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Dev), () => { }),
            new Relogios(_mono, _sistema, _rede),
            Limites.Dev,
            () => ListaPadrao.Carregar(true),
            _log.Add,
            endurecimento: end);

        var r = motor.IniciarSessao(TimeSpan.FromMinutes(3));
        Assert.True(r.Aceita);
        Assert.True(motor.Status().Ativa);
        Assert.Contains("0.0.0.0", System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(_hosts)));
        Assert.True(falso.HostsEndurecido);
        Assert.True(falso.SafeBootAtivo);
        Assert.True(falso.TarefaVigiaAtiva);
    }

    [Fact]
    public void W08_VigiaServico_AgendaAtivaEServicoParado_ReligaSemReinstalar()
    {
        var acoes = new AcoesVigiaFalsas { ServicoExiste = true, ServicoRodando = false };
        var cfg = ConfigServico.Dev with { PastaDados = _pasta };
        var rel = new Relogios(_mono, _sistema, _rede);
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)");
        var hosts = new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Dev), () => { });
        var agoraLocal = _rede.Hora!.Value.ToLocalTime();
        var agenda = new Agenda([new Horario([1, 2, 3, 4, 5, 6, 7],
            agoraLocal.AddMinutes(-5).ToString("HH:mm"),
            agoraLocal.AddMinutes(25).ToString("HH:mm"), true)]);
        new RepositorioAgenda(Path.Combine(_pasta, "agenda.json")).Salvar(new RegistroAgenda(agenda, _rede.Hora.Value, false));

        var r = VigiaServico.Executar(cfg, @"C:\Foco\Foco.Servico.exe", acoes, falso, hosts, rel);
        Assert.True(r.BloqueioAtivo);
        Assert.True(r.Agiu);
        Assert.False(acoes.Reinstalado);
        Assert.True(acoes.Iniciado);
    }

    // ---- Regressões exigidas na Rodada 2 ----

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    [InlineData("{ json invalido")]
    public void W08_R2_Item1_ManifestoPerdidoVazioOuCorrompidoComDescritoresEndurecidos_ReverterRestauraComprovadamente(string? conteudoManifesto)
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)(A;;FA;;;SY)");
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var aplicador = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);

        Assert.Equal(0, aplicador.Aplicar().Erros);
        Assert.True(MontadorEndurecimento.EhSddlServicoEndurecido(falso.SddlServico));
        Assert.True(falso.HostsEndurecido);

        // Remove/corrompe manifesto, backup e coordenação para provar a recuperação pela cópia da sessão.
        foreach (var arq in Directory.GetFiles(_pasta, "endurecimento-*"))
            File.Delete(arq);
        var coord = Path.Combine(_pasta, "hosts-acl-coordenacao.json");
        if (File.Exists(coord)) File.Delete(coord);
        if (conteudoManifesto is not null)
            File.WriteAllText(manifesto, conteudoManifesto);

        var rev = aplicador.Reverter();
        Assert.True(rev.Alterou);
        Assert.Equal(0, rev.Erros);
        Assert.False(MontadorEndurecimento.EhSddlServicoEndurecido(falso.SddlServico));
        Assert.Equal(SddlServicoOriginalExemplo, falso.SddlServico);
        Assert.Equal("D:AI(A;;FA;;;BA)(A;;FA;;;SY)", falso.SddlHosts);
        Assert.False(falso.HostsEndurecido);
        Assert.False(File.Exists(manifesto));
    }

    [Fact]
    public void W08_R2_Item1_BackupImutavel_RestauraOriginaisExatosMesmoSeManifestoForPerdidoOuVazio()
    {
        const string sddlCustom = "O:SYG:SYD:(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCLCSWLOCRRC;;;AU)(A;;CCLCSWLOCRRC;;;LS)";
        const string sddlHostsCustom = "D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;0x1200a9;;;BU)";
        var falso = new SistemaEndurecimentoFalso(sddlCustom, sddlHostsCustom);
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var aplicador = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);

        Assert.Equal(0, aplicador.Aplicar().Erros);
        File.WriteAllText(manifesto, "{}");

        var rev = aplicador.Reverter();
        Assert.Equal(0, rev.Erros);
        Assert.Equal(sddlCustom, falso.SddlServico);
        Assert.Equal(sddlHostsCustom, falso.SddlHosts);
        Assert.False(falso.HostsEndurecido);
    }

    [Fact]
    public void W08_R2_Item1_ReiniciaAplicarSemManifestoComBackup_PreservaOriginaisParaReversao()
    {
        const string sddlCustom = "O:SYG:SYD:(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCLCSWLOCRRC;;;AU)(A;;CCLCSWLOCRRC;;;LS)";
        const string sddlHostsCustom = "D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;0x1200a9;;;BU)";
        var falso = new SistemaEndurecimentoFalso(sddlCustom, sddlHostsCustom);
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var aplicador = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);

        Assert.Equal(0, aplicador.Aplicar().Erros);
        File.Delete(manifesto);

        // Novo ciclo com objetos já endurecidos e manifesto perdido deve reconstruir os originais a partir do backup imutável.
        var aplicadorReiniciado = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        Assert.Equal(0, aplicadorReiniciado.Aplicar().Erros);
        Assert.True(File.Exists(manifesto));

        Assert.Equal(0, aplicadorReiniciado.Reverter().Erros);
        Assert.Equal(sddlCustom, falso.SddlServico);
        Assert.Equal(sddlHostsCustom, falso.SddlHosts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void W08_R2_Item2_VigiaComBloqueioExpiradoEServicoParadoOuAusente_LimpaTodasCamadasERemoveTarefa(bool servicoExiste)
    {
        var pastaDados = Path.Combine(_pasta, "dev-vigia");
        Directory.CreateDirectory(pastaDados);
        var cfg = ConfigServico.Dev with { PastaDados = pastaDados };
        var acoes = new AcoesVigiaFalsas { ServicoExiste = servicoExiste, ServicoRodando = false };
        var rel = new Relogios(_mono, _sistema, _rede);

        // Sessão já expirada em disco
        var sessao = Sessao.Iniciar(TimeSpan.FromMinutes(2), rel, Limites.Dev).Sessao!;
        new RepositorioSessao(Path.Combine(pastaDados, "sessao.json")).Salvar(sessao.GerarEstado());
        var hosts = new AplicadorHosts(_hosts, Path.Combine(pastaDados, "hosts.foco-original"), new MontadorHosts(MarcadoresHosts.Dev), () => { });
        hosts.Aplicar(["instagram.com"]);

        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)(A;;FA;;;SY)");
        var manifesto = Path.Combine(pastaDados, "endurecimento-manifesto.json");
        var end = new AplicadorEndurecimento(manifesto, cfg, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        Assert.Equal(0, end.Aplicar().Erros);

        // Tempo avança -> sessão expirou com serviço parado/ausente
        _mono.Avancar(TimeSpan.FromMinutes(5));
        _rede.Hora = _rede.Hora!.Value.AddMinutes(5);

        var r = VigiaServico.Executar(cfg, @"C:\Foco\Foco.Servico.exe", acoes, falso, hosts, rel);
        Assert.False(r.BloqueioAtivo);
        Assert.True(r.Agiu);
        Assert.False(acoes.Reinstalado);
        Assert.False(acoes.Iniciado);
        Assert.Equal(HostsOriginal, System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(_hosts)));
        Assert.False(falso.HostsEndurecido);
        Assert.False(falso.SafeBootAtivo);
        Assert.False(falso.TarefaVigiaAtiva);
        Assert.False(File.Exists(manifesto));
    }

    [Fact]
    public void W08_R2_Item2_VigiaComErroTransitorioDeLeitura_NaoAgeCegamente()
    {
        var pastaDados = Path.Combine(_pasta, "dev-transitorio");
        Directory.CreateDirectory(pastaDados);
        var cfg = ConfigServico.Dev with { PastaDados = pastaDados };
        var acoes = new AcoesVigiaFalsas { ServicoExiste = false, ServicoRodando = false };
        var rel = new Relogios(_mono, _sistema, _rede);
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)") { SafeBootAtivo = true, TarefaVigiaAtiva = true };
        var hosts = new AplicadorHosts(_hosts, Path.Combine(pastaDados, "hosts.foco-original"), new MontadorHosts(MarcadoresHosts.Dev), () => { });

        var sessao = Sessao.Iniciar(TimeSpan.FromMinutes(2), rel, Limites.Dev).Sessao!;
        var arqSessao = Path.Combine(pastaDados, "sessao.json");
        new RepositorioSessao(arqSessao).Salvar(sessao.GerarEstado());

        using var trava = new FileStream(arqSessao, FileMode.Open, FileAccess.Read, FileShare.None);
        var r = VigiaServico.Executar(cfg, @"C:\Foco\Foco.Servico.exe", acoes, falso, hosts, rel);
        Assert.False(r.Agiu);
        Assert.False(acoes.Reinstalado);
        Assert.False(acoes.Iniciado);
        Assert.True(falso.SafeBootAtivo);
        Assert.True(falso.TarefaVigiaAtiva);
    }

    [Fact]
    public void W08_R2_Item2_Vigia_CorridaComFimDoBloqueioDuranteReinstalacao_RevalidaENaoReligaServicoExpirado()
    {
        var pastaDados = Path.Combine(_pasta, "dev-corrida");
        Directory.CreateDirectory(pastaDados);
        var cfg = ConfigServico.Dev with { PastaDados = pastaDados };
        var rel = new Relogios(_mono, _sistema, _rede);
        var sessao = Sessao.Iniciar(TimeSpan.FromMinutes(2), rel, Limites.Dev).Sessao!;
        new RepositorioSessao(Path.Combine(pastaDados, "sessao.json")).Salvar(sessao.GerarEstado());

        var hosts = new AplicadorHosts(_hosts, Path.Combine(pastaDados, "hosts.foco-original"), new MontadorHosts(MarcadoresHosts.Dev), () => { });
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)") { SafeBootAtivo = true, TarefaVigiaAtiva = true };
        var acoes = new AcoesVigiaFalsas
        {
            ServicoExiste = false,
            ServicoRodando = false,
            AoInstalar = () =>
            {
                // Sessão expira no meio da reinstalação -> revalidação antes de IniciarServico deve abortar inicialização e limpar!
                _mono.Avancar(TimeSpan.FromMinutes(5));
                _rede.Hora = _rede.Hora!.Value.AddMinutes(5);
            }
        };

        var r = VigiaServico.Executar(cfg, @"C:\Foco\Foco.Servico.exe", acoes, falso, hosts, rel);
        Assert.False(r.BloqueioAtivo);
        Assert.False(acoes.Iniciado);
        Assert.False(falso.SafeBootAtivo);
        Assert.False(falso.TarefaVigiaAtiva);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void W08_R2_Item3_SobreposicaoProdEDevNoHosts_MantemAclEndurecidaAteOUltimoTerminar(bool prodPrimeiro)
    {
        const string sddlHostsOriginal = "D:AI(A;;FA;;;BA)(A;;FA;;;SY)(A;;0x1200a9;;;BU)";
        var pastaProd = Path.Combine(_pasta, "Producao");
        var pastaDev = Path.Combine(_pasta, "Dev");
        Directory.CreateDirectory(pastaProd);
        Directory.CreateDirectory(pastaDev);

        var cfgProd = ConfigServico.Producao with { PastaDados = pastaProd };
        var cfgDev = ConfigServico.Dev with { PastaDados = pastaDev };
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, sddlHostsOriginal);

        var endProd = new AplicadorEndurecimento(Path.Combine(pastaProd, "endurecimento-manifesto.json"), cfgProd, @"C:\Foco\Prod\Foco.Servico.exe", falso, _log.Add);
        var endDev = new AplicadorEndurecimento(Path.Combine(pastaDev, "endurecimento-manifesto.json"), cfgDev, @"C:\Foco\Dev\Foco.Servico.exe", falso, _log.Add);

        var primeiro = prodPrimeiro ? endProd : endDev;
        var segundo = prodPrimeiro ? endDev : endProd;

        Assert.Equal(0, primeiro.Aplicar().Erros);
        Assert.True(falso.HostsEndurecido);

        Assert.Equal(0, segundo.Aplicar().Erros);
        Assert.True(falso.HostsEndurecido);

        // Primeiro ambiente termina enquanto o segundo segue ativo -> ACL do hosts DEVE continuar endurecida!
        Assert.Equal(0, primeiro.Reverter().Erros);
        Assert.True(falso.HostsEndurecido);

        // Último ambiente termina -> ACL do hosts volta ao original exato!
        Assert.Equal(0, segundo.Reverter().Erros);
        Assert.False(falso.HostsEndurecido);
        Assert.Equal(sddlHostsOriginal, falso.SddlHosts);
    }

    [Fact]
    public void W08_R2_Item3_ManifestoComAmbienteOuNomesDoOutroAmbiente_RejeitadoSemTocarOutroAmbiente()
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)")
        {
            SafeBootAtivo = true,
            TarefaVigiaAtiva = true
        };
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        File.WriteAllText(manifesto, """
            {
              "Versao": 2,
              "Ambiente": "Producao",
              "NomeServico": "FocoServico",
              "SafeBootCriado": true,
              "NomeSafeBoot": "FocoServico",
              "TarefaVigiaCriada": true,
              "NomeTarefaVigia": "FocoVigia"
            }
            """);

        var aplicadorDev = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        aplicadorDev.Reverter();

        Assert.True(File.Exists(manifesto + ".corrompido"));
        Assert.DoesNotContain("FocoServico", falso.ServicosMutados);
        Assert.DoesNotContain("FocoVigia", falso.TarefasMutadas);
    }

    [Fact]
    public void W08_R2_Item4_ClassesReaisDeProducao_NaoExpoemBypassPublicoERecusamForaDoContexto()
    {
        var tipos = new[] { typeof(SistemaEndurecimentoWindows), typeof(AcoesVigiaWindows), typeof(AplicadorEndurecimento), typeof(VigiaServico) };
        foreach (var tipo in tipos)
        {
            foreach (var ctor in tipo.GetConstructors())
                Assert.DoesNotContain(ctor.GetParameters(), p => p.Name is "permitirSistemaReal" or "valorGithubActions" or "ehSystem");
            foreach (var metodo in tipo.GetMethods())
                Assert.DoesNotContain(metodo.GetParameters(), p => p.Name is "permitirSistemaReal" or "valorGithubActions" or "ehSystem");
        }
    }

    [Fact]
    public void W08_R2_Item6_MotorServico_ExcecaoNoHosts_NaoPulaEndurecimentoNemReversao()
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)");
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var end = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        var motor = new MotorServico(
            _pasta,
            new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Dev), () => { }),
            new Relogios(_mono, _sistema, _rede),
            Limites.Dev,
            () => ListaPadrao.Carregar(true),
            _log.Add,
            endurecimento: end);

        using (new FileStream(_hosts, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var r = motor.IniciarSessao(TimeSpan.FromMinutes(2));
            Assert.True(r.Aceita);
            Assert.True(MontadorEndurecimento.EhSddlServicoEndurecido(falso.SddlServico));
            Assert.True(falso.HostsEndurecido);
            Assert.True(falso.SafeBootAtivo);
            Assert.True(falso.TarefaVigiaAtiva);
        }

        _mono.Avancar(TimeSpan.FromMinutes(3));
        _rede.Hora = _rede.Hora!.Value.AddMinutes(3);

        using (new FileStream(_hosts, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            motor.Tick();
            Assert.Equal(SddlServicoOriginalExemplo, falso.SddlServico);
            Assert.False(falso.HostsEndurecido);
            Assert.False(falso.SafeBootAtivo);
            // O arquivo ainda está indisponível. A limpeza só se confirma no próximo ciclo.
            Assert.True(falso.TarefaVigiaAtiva);
        }
        motor.Tick();
        Assert.False(falso.TarefaVigiaAtiva);
        Assert.False(File.Exists(manifesto));
    }

    [Fact]
    public void W08_R2_Item6_FalhaDePersistenciaNoManifesto_NaoSujaMemoriaNemMutaCamada()
    {
        var falso = new SistemaEndurecimentoFalso("D:(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)", "D:AI(A;;FA;;;BA)");
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var aplicador = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);

        // Trava o arquivo temporário para impedir gravação atômica do manifesto durante a 1ª camada.
        using (new FileStream(manifesto + ".foco.tmp", FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            var res = aplicador.Aplicar();
            Assert.True(res.Erros > 0);
            Assert.False(MontadorEndurecimento.EhSddlServicoEndurecido(falso.SddlServico));
            Assert.False(falso.HostsEndurecido);
        }
    }

    [Theory]
    [InlineData("O:BAG:SYD:P(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)(A;;CCLCSWRPLOCRRC;;;BA)(A;;CCLCSWLOCRRC;;;AU)(A;;CCLCSWLOCRRC;;;BU)(A;;CCLCSWLOCRRC;;;IU)(A;;CCLCSWLOCRRC;;;SU)")]
    [InlineData("O:SYG:SYD:P(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)(A;;GA;;;BA)(A;;CCLCSWLOCRRC;;;AU)(A;;CCLCSWLOCRRC;;;BU)(A;;CCLCSWLOCRRC;;;IU)(A;;CCLCSWLOCRRC;;;SU)")]
    [InlineData("O:SYG:SYD:P(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)(A;;0x000F01FF;;;BA)(A;;CCLCSWLOCRRC;;;AU)(A;;CCLCSWLOCRRC;;;BU)(A;;CCLCSWLOCRRC;;;IU)(A;;CCLCSWLOCRRC;;;SU)")]
    [InlineData("O:SYG:SYD:P(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)(A;;0x00040000;;;BA)(A;;CCLCSWLOCRRC;;;AU)(A;;CCLCSWLOCRRC;;;BU)(A;;CCLCSWLOCRRC;;;IU)(A;;CCLCSWLOCRRC;;;SU)")]
    [InlineData("O:SYG:SYD:P(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)(A;;CCLCSWRPLOCRRC;;;BA)")]
    public void W08_R2_Item7_EhSddlServicoEndurecido_RejeitaOwnerNaoSystemMascarasGenericasNumericasEFaltaDeLeitura(string sddl)
    {
        Assert.False(MontadorEndurecimento.EhSddlServicoEndurecido(sddl));
    }

    [Fact]
    public void W08_R2_Item7_EndurecimentoHosts_ValidadorExigeLeituraETambemRejeitaEscritaParcial()
    {
        // Falta NetworkService/LocalService de leitura -> deve ser rejeitado
        var semDnsService = new FileSecurity();
        semDnsService.SetAccessRuleProtection(true, false);
        semDnsService.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        semDnsService.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.ReadAndExecute, AccessControlType.Allow));
        Assert.False(EndurecimentoHosts.EhSegurancaEndurecida(semDnsService));

        // AppendData concedido a BuiltinUsers -> deve ser rejeitado
        var comAppend = EndurecimentoHosts.CriarSeguranca();
        comAppend.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.AppendData, AccessControlType.Allow));
        Assert.False(EndurecimentoHosts.EhSegurancaEndurecida(comAppend));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LimpezaPorOutroProcesso_PreservaPermissaoPosteriorMesmoAposRecriacao(bool cicloInativo)
    {
        const string padrao = "O:SYG:SYD:(A;;GA;;;SY)(A;;GA;;;BA)";
        const string personalizado = padrao + "(A;;CCLCSWLOCRRC;;;LS)";
        var falso = new SistemaEndurecimentoFalso(padrao, "D:AI(A;;FA;;;BA)");
        AplicadorEndurecimento Novo() => new(Path.Combine(_pasta, "end.json"),
            ConfigServico.Dev, "fake.exe", falso, _log.Add);
        var servico = Novo();
        Assert.Equal(0, servico.Aplicar().Erros);
        Assert.Equal(0, Novo().Reverter().Erros);
        Assert.Equal(padrao, falso.SddlServico);
        falso.SddlServico = personalizado;
        if (cicloInativo)
        {
            Assert.Equal(0, servico.Reverter().Erros);
            Assert.Equal(personalizado, falso.SddlServico);
        }
        Assert.Equal(0, servico.Aplicar().Erros);
        falso.SddlServico = padrao;
        var recriado = Novo();
        Assert.Equal(0, recriado.Aplicar().Erros);
        Assert.Equal(0, recriado.Reverter().Erros);
        Assert.Equal(personalizado, falso.SddlServico);
    }

    [Fact]
    public void W08_R2_Item7_ServicoRecriadoComSddlPersonalizadoOriginal_RestauraSddlPersonalizado()
    {
        const string sddlPersonalizado =
            "O:SYG:SYD:(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCLCSWLOCRRC;;;AU)(A;;CCLCSWLOCRRC;;;LS)";
        var falso = new SistemaEndurecimentoFalso(sddlPersonalizado, "D:AI(A;;FA;;;BA)");
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var aplicador = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);

        Assert.Equal(0, aplicador.Aplicar().Erros);

        // Simula exclusão + recriação pelo vigia com SDDL padrão diferente do original personalizado
        falso.SddlServico = "O:BAG:SYD:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)";
        Assert.Equal(0, aplicador.Aplicar().Erros);
        Assert.True(MontadorEndurecimento.EhSddlServicoEndurecido(falso.SddlServico));

        Assert.Equal(0, aplicador.Reverter().Erros);
        Assert.Equal(sddlPersonalizado, falso.SddlServico);
    }

    [Theory]
    [InlineData("ERROR: The system cannot find the file specified.", true)]
    [InlineData("ERRO: O sistema não pode encontrar o arquivo especificado.", true)]
    [InlineData("ERROR: Access is denied.", false)]
    [InlineData("ERROR: The RPC server is unavailable.", false)]
    [InlineData("", false)]
    public void W08_R2_Item6_ClassificacaoSchtasks_DistingueNaoExisteDeErroOperacional(string saida, bool esperadoInexistente)
    {
        Assert.Equal(esperadoInexistente, SistemaEndurecimentoWindows.EhSaidaTarefaInexistente(saida));
    }

    [Fact]
    public void DecodificarSaida_Cp850_PreservaAcentoEClassificaTarefaInexistente()
    {
        if (!OperatingSystem.IsWindows()) return;
        var bytes = System.Text.Encoding.ASCII.GetBytes("ERRO: O sistema n")
            .Concat(new byte[] { 0xC6 })
            .Concat(System.Text.Encoding.ASCII.GetBytes("o pode encontrar o arquivo especificado."))
            .ToArray();
        var texto = SistemaEndurecimentoWindows.DecodificarSaida(bytes, 850);
        Assert.Contains("não", texto);
        Assert.Equal("ERRO: O sistema não pode encontrar o arquivo especificado.", texto);
        Assert.True(SistemaEndurecimentoWindows.EhSaidaTarefaInexistente(texto));
    }

    [Theory]
    [InlineData("ERRO: O sistema n\uFFFDo pode encontrar o arquivo especificado.", true)]
    [InlineData("ERRO: O sistema n\uFFFDo pode encontrar o caminho especificado.", true)]
    [InlineData("ERRO: Acesso negado.", false)]
    [InlineData("ERROR: Access is denied.", false)]
    public void EhSaidaTarefaInexistente_SaidaCorrompidaOuErroOperacional(string saida, bool esperadoInexistente)
    {
        Assert.Equal(esperadoInexistente, SistemaEndurecimentoWindows.EhSaidaTarefaInexistente(saida));
    }

    [Fact]
    public void W08_R2_Item6_SemManifesto_DetectaERemoveArtefatoParcialDeSafeBootETarefa()
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)")
        {
            SafeBootParcial = true,
            TarefaVigiaParcial = true
        };
        var manifesto = Path.Combine(_pasta, "endurecimento-manifesto.json");
        var aplicador = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);

        var rev = aplicador.Reverter();
        Assert.True(rev.Alterou);
        Assert.Equal(0, rev.Erros);
        Assert.False(falso.SafeBootParcial);
        Assert.False(falso.TarefaVigiaParcial);
    }

    [Fact]
    public void W08_R2_Item7_HostsAclHerancaProtegidaENaoProtegida_RoundTripEmArquivoTemporario()
    {
        if (!OperatingSystem.IsWindows()) return;
        var arq = Path.Combine(_pasta, "hosts-heranca-teste");
        File.WriteAllText(arq, HostsOriginal);

        // 1. ACL herdada (não protegida) com regra explícita adicional
        var segHerdada = new FileInfo(arq).GetAccessControl(AccessControlSections.Access);
        segHerdada.SetAccessRuleProtection(isProtected: false, preserveInheritance: true);
        segHerdada.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
            FileSystemRights.ReadAndExecute, AccessControlType.Allow));
        new FileInfo(arq).SetAccessControl(segHerdada);
        var sddlHerdadaAntes = new FileInfo(arq).GetAccessControl(AccessControlSections.Access)
            .GetSecurityDescriptorSddlForm(AccessControlSections.Access)!;

        new FileInfo(arq).SetAccessControl(EndurecimentoHosts.CriarSeguranca());
        Assert.True(EndurecimentoHosts.EhSegurancaEndurecida(new FileInfo(arq).GetAccessControl(AccessControlSections.Access)));

        var restaurarHerdada = new FileSecurity();
        restaurarHerdada.SetSecurityDescriptorSddlForm(sddlHerdadaAntes, AccessControlSections.Access);
        new FileInfo(arq).SetAccessControl(restaurarHerdada);
        var segHerdadaDepois = new FileInfo(arq).GetAccessControl(AccessControlSections.Access);
        Assert.False(segHerdadaDepois.AreAccessRulesProtected);
        Assert.Equal(sddlHerdadaAntes, segHerdadaDepois.GetSecurityDescriptorSddlForm(AccessControlSections.Access));

        // 2. ACL protegida personalizada
        var segProtegida = new FileSecurity();
        segProtegida.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        segProtegida.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        segProtegida.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.Modify, AccessControlType.Allow));
        new FileInfo(arq).SetAccessControl(segProtegida);
        var sddlProtegidaAntes = new FileInfo(arq).GetAccessControl(AccessControlSections.Access)
            .GetSecurityDescriptorSddlForm(AccessControlSections.Access)!;

        new FileInfo(arq).SetAccessControl(EndurecimentoHosts.CriarSeguranca());
        var restaurarProtegida = new FileSecurity();
        restaurarProtegida.SetSecurityDescriptorSddlForm(sddlProtegidaAntes, AccessControlSections.Access);
        new FileInfo(arq).SetAccessControl(restaurarProtegida);
        var segProtegidaDepois = new FileInfo(arq).GetAccessControl(AccessControlSections.Access);
        Assert.True(segProtegidaDepois.AreAccessRulesProtected);
        Assert.Equal(sddlProtegidaAntes, segProtegidaDepois.GetSecurityDescriptorSddlForm(AccessControlSections.Access));
    }

    // ---- Regressões exigidas na Rodada 3 ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void R4_VigiaUltimo(bool bloquearBackup)
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)(A;;FA;;;SY)");
        var app = new AplicadorEndurecimento(Path.Combine(_pasta,"end.json"), ConfigServico.Dev, "fake.exe", falso, _log.Add);
        Assert.Equal(0, app.Aplicar().Erros);
        falso.IgnorarRemocao = !bloquearBackup;
        using (bloquearBackup ? File.Open(Path.Combine(_pasta,"end.backup.json"),FileMode.Open,FileAccess.Read,FileShare.Read) : null)
        {
            Assert.True(app.Reverter().Erros > 0);
            Assert.True(falso.TarefaVigiaAtiva);
        }
        falso.IgnorarRemocao = false;
        Assert.Equal(0, app.Reverter().Erros);
        Assert.False(falso.TarefaVigiaAtiva);
    }

    [Fact]
    public void R4_SemOrigem()
    {
        var svc = MontadorEndurecimento.SddlServicoEndurecido(SddlServicoOriginalExemplo);
        const string acl = "D:P(A;;FA;;;SY)(A;;FR;;;BA)";
        var falso = new SistemaEndurecimentoFalso(svc, acl) { HostsEndurecido = true };
        var app = new AplicadorEndurecimento(Path.Combine(_pasta,"end.json"), ConfigServico.Dev, "fake.exe", falso, _log.Add);
        var resultado = app.Reverter();
        Assert.Equal(svc, falso.SddlServico);
        Assert.Equal(acl, falso.SddlHosts);
        Assert.True(resultado.Erros > 0);
    }

    [Fact]
    public void R4_PoliticaInacessivel()
    {
        var pastaDados = Path.Combine(_pasta, "dev-r3-hosts-falha");
        Directory.CreateDirectory(pastaDados);
        var cfg = ConfigServico.Dev with { PastaDados = pastaDados };
        var acoes = new AcoesVigiaFalsas { ServicoExiste = true, ServicoRodando = false };
        var rel = new Relogios(_mono, _sistema, _rede);

        var sessao = Sessao.Iniciar(TimeSpan.FromMinutes(2), rel, Limites.Dev).Sessao!;
        new RepositorioSessao(Path.Combine(pastaDados, "sessao.json")).Salvar(sessao.GerarEstado());
        var hosts = new AplicadorHosts(_hosts, Path.Combine(pastaDados, "hosts.foco-original"), new MontadorHosts(MarcadoresHosts.Dev), () => { });
        hosts.Aplicar(["instagram.com"]);

        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)(A;;FA;;;SY)");
        var manifesto = Path.Combine(pastaDados, "endurecimento-manifesto.json");
        var end = new AplicadorEndurecimento(manifesto, cfg, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        Assert.Equal(0, end.Aplicar().Erros);

        // Expira com serviço parado
        _mono.Avancar(TimeSpan.FromMinutes(5));
        _rede.Hora = _rede.Hora!.Value.AddMinutes(5);

        var politica = Path.Combine(pastaDados, "politicas-manifesto.json");
        var registro = new RegistroFalsoPoliticas();
        var legado = new AplicadorPoliticas(politica, registro, () => []);
        Assert.Equal(0, legado.Aplicar(["example.org"]).Erros);
        void Tentar() => VigiaServico.Executar(cfg, "fake.exe", acoes, falso, hosts, rel, politicas: legado);
        using (File.Open(politica, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Tentar();
            Assert.True(falso.TarefaVigiaAtiva);
            Assert.True(File.Exists(manifesto));
        }
        registro.CaminhoQueFalha = @"SOFTWARE\Policies\Google\Chrome";
        Tentar();
        Assert.True(falso.TarefaVigiaAtiva);
        Assert.True(File.Exists(politica));
        registro.CaminhoQueFalha = null;
        Tentar();
        Assert.False(File.Exists(politica));
        Assert.False(falso.TarefaVigiaAtiva);
    }

    [Fact]
    public void W08_R3_Item1_VigiaComFalhaEmHostsRemover_PreservaTarefaVigiaERetentaAteLimpezaCompleta()
    {
        var pastaDados = Path.Combine(_pasta, "dev-r3-hosts-falha");
        Directory.CreateDirectory(pastaDados);
        var cfg = ConfigServico.Dev with { PastaDados = pastaDados };
        var acoes = new AcoesVigiaFalsas { ServicoExiste = true, ServicoRodando = false };
        var rel = new Relogios(_mono, _sistema, _rede);

        var sessao = Sessao.Iniciar(TimeSpan.FromMinutes(2), rel, Limites.Dev).Sessao!;
        new RepositorioSessao(Path.Combine(pastaDados, "sessao.json")).Salvar(sessao.GerarEstado());
        var hosts = new AplicadorHosts(_hosts, Path.Combine(pastaDados, "hosts.foco-original"), new MontadorHosts(MarcadoresHosts.Dev), () => { });
        hosts.Aplicar(["instagram.com"]);

        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)(A;;FA;;;SY)");
        var manifesto = Path.Combine(pastaDados, "endurecimento-manifesto.json");
        var end = new AplicadorEndurecimento(manifesto, cfg, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        Assert.Equal(0, end.Aplicar().Erros);

        // Expira com serviço parado
        _mono.Avancar(TimeSpan.FromMinutes(5));
        _rede.Hora = _rede.Hora!.Value.AddMinutes(5);

        // Bloqueia o arquivo hosts para forçar falha em hosts.Remover()
        using (new FileStream(_hosts, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var r1 = VigiaServico.Executar(cfg, @"C:\Foco\Foco.Servico.exe", acoes, falso, hosts, rel);
            Assert.False(r1.BloqueioAtivo);
            Assert.True(falso.TarefaVigiaAtiva);
            Assert.True(File.Exists(manifesto));
            Assert.DoesNotContain("limpeza concluída", File.ReadAllText(cfg.ArquivoLog), StringComparison.OrdinalIgnoreCase);
        }

        // Na retentativa sem trava, hosts e todas as demais camadas limpam e só então a tarefa é removida
        var r2 = VigiaServico.Executar(cfg, @"C:\Foco\Foco.Servico.exe", acoes, falso, hosts, rel);
        Assert.False(r2.BloqueioAtivo);
        Assert.True(r2.Agiu);
        Assert.Equal(HostsOriginal, System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(_hosts)));
        Assert.False(falso.HostsEndurecido);
        Assert.False(falso.SafeBootAtivo);
        Assert.False(falso.TarefaVigiaAtiva);
        Assert.False(File.Exists(manifesto));
        Assert.Contains("limpeza concluída", File.ReadAllText(cfg.ArquivoLog), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("sddl")]
    [InlineData("acl")]
    [InlineData("safeboot")]
    public void W08_R3_Item1_ReverterComFalhaEmCamada_PreservaTarefaVigiaESoRemoveQuandoZeroErros(string camadaComFalha)
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)(A;;FA;;;SY)");
        var manifesto = Path.Combine(_pasta, $"endurecimento-r3-1b-{camadaComFalha}.json");
        var aplicador = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        Assert.Equal(0, aplicador.Aplicar().Erros);

        falso.FalharAoRestaurarSddlServico = camadaComFalha == "sddl";
        falso.FalharAoRestaurarSddlHosts = camadaComFalha == "acl";
        falso.FalharAoRemoverSafeBoot = camadaComFalha == "safeboot";

        var rev1 = aplicador.Reverter();
        Assert.True(rev1.Erros > 0);
        Assert.True(falso.TarefaVigiaAtiva);
        Assert.True(File.Exists(manifesto));

        falso.FalharAoRestaurarSddlServico = false;
        falso.FalharAoRestaurarSddlHosts = false;
        falso.FalharAoRemoverSafeBoot = false;

        var rev2 = aplicador.Reverter();
        Assert.Equal(0, rev2.Erros);
        Assert.False(falso.TarefaVigiaAtiva);
        Assert.False(File.Exists(manifesto));
    }

    [Fact]
    public async Task W08_R3_Item2_ContencaoNaTravaDeCoordenacao_NaoProssegueSemAdquirirERetornaErroRecuperavel()
    {
        const string sddlHostsOriginal = "D:AI(A;;FA;;;BA)(A;;FA;;;SY)(A;;0x1200a9;;;BU)";
        var pastaProd = Path.Combine(_pasta, "ProdCont");
        var pastaDev = Path.Combine(_pasta, "DevCont");
        Directory.CreateDirectory(pastaProd);
        Directory.CreateDirectory(pastaDev);

        var cfgProd = ConfigServico.Producao with { PastaDados = pastaProd };
        var cfgDev = ConfigServico.Dev with { PastaDados = pastaDev };
        var caminhoCoord = Path.Combine(_pasta, "hosts-acl-coordenacao.json");

        using var entrouNaTrava = new ManualResetEventSlim(false);
        using var liberarProd = new ManualResetEventSlim(false);

        var falsoProd = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, sddlHostsOriginal)
        {
            AoAplicarAclHosts = () =>
            {
                entrouNaTrava.Set();
                liberarProd.Wait(TimeSpan.FromSeconds(10));
            }
        };
        var falsoDev = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, sddlHostsOriginal);

        var endProd = new AplicadorEndurecimento(Path.Combine(pastaProd, "endurecimento-manifesto.json"), cfgProd, @"C:\Foco\Prod\Foco.Servico.exe", falsoProd, _log.Add, caminhoCoord);
        Assert.Equal(TimeSpan.FromSeconds(5), endProd.TimeoutTravaCoordenacao);
        var endDev = new AplicadorEndurecimento(Path.Combine(pastaDev, "endurecimento-manifesto.json"), cfgDev, @"C:\Foco\Dev\Foco.Servico.exe", falsoDev, _log.Add, caminhoCoord)
        {
            TimeoutTravaCoordenacao = TimeSpan.FromMilliseconds(250)
        };

        var tarefaProd = Task.Run(() => endProd.Aplicar());
        Assert.True(entrouNaTrava.Wait(TimeSpan.FromSeconds(5)), "PROD deveria adquirir a trava e iniciar a mutação da ACL.");

        var rDevDuranteContencao = endDev.Aplicar();
        Assert.True(rDevDuranteContencao.Erros > 0, "Sem adquirir a trava, DEV deveria falhar de forma recuperável.");
        Assert.Equal(0, falsoDev.ChamadasAplicarAclHosts);

        liberarProd.Set();
        var rProd = await tarefaProd;
        Assert.Equal(0, rProd.Erros);

        // Após liberação da trava, DEV consegue aplicar na retentativa
        var rDevDepois = endDev.Aplicar();
        Assert.Equal(0, rDevDepois.Erros);
    }

    [Theory]
    [InlineData("servico")]
    [InlineData("hosts")]
    public void W08_R3_Item3_RestauracaoParcialSemEndurecimento_DetectadaComoErroEPreservaBackup(string alvo)
    {
        const string sddlSvcOriginal = "O:SYG:SYD:(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCLCSWLOCRRC;;;AU)(A;;CCLCSWLOCRRC;;;LS)";
        const string sddlHostsOriginal = "D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;0x1200a9;;;BU)";
        var falso = new SistemaEndurecimentoFalso(sddlSvcOriginal, sddlHostsOriginal);
        var manifesto = Path.Combine(_pasta, $"endurecimento-r3-3a-{alvo}.json");
        var backup = Path.Combine(_pasta, $"endurecimento-r3-3a-{alvo}.backup.json");
        var aplicador = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);

        Assert.Equal(0, aplicador.Aplicar().Erros);
        Assert.True(File.Exists(backup));

        // Simula restauração parcial que remove o endurecimento (!EhEndurecido), mas deixa direitos originais faltando
        if (alvo == "servico")
            falso.SddlServicoParcialNaReversao = "O:SYG:SYD:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCLCSWRPLOCRRC;;;BA)";
        else
            falso.SddlHostsParcialNaReversao = "D:(A;;FA;;;SY)(A;;0x1200a9;;;BU)";

        var rev1 = aplicador.Reverter();
        Assert.True(rev1.Erros > 0, "Restauração parcial com direitos originais faltando deve ser detectada como erro.");
        Assert.True(File.Exists(backup), "Backup deve ser preservado enquanto equivalência da restauração não for confirmada.");
        Assert.True(falso.TarefaVigiaAtiva);

        falso.SddlServicoParcialNaReversao = null;
        falso.SddlHostsParcialNaReversao = null;
        var rev2 = aplicador.Reverter();
        Assert.Equal(0, rev2.Erros);
        Assert.Equal(sddlSvcOriginal, falso.SddlServico);
        Assert.Equal(sddlHostsOriginal, falso.SddlHosts);
        Assert.False(File.Exists(backup));
        Assert.False(falso.TarefaVigiaAtiva);
    }

    [Fact]
    public void W08_R3_Item3_DescritorResidualParcialmenteAlteradoSemManifesto_RestauradoPeloBackup()
    {
        const string sddlSvcOriginal = "O:SYG:SYD:(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCLCSWLOCRRC;;;AU)(A;;CCLCSWLOCRRC;;;LS)";
        const string sddlHostsOriginal = "D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;0x1200a9;;;BU)";
        var falso = new SistemaEndurecimentoFalso(sddlSvcOriginal, sddlHostsOriginal);
        var manifesto = Path.Combine(_pasta, "endurecimento-r3-3b.json");
        var backup = Path.Combine(_pasta, "endurecimento-r3-3b.backup.json");
        var aplicador = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);

        Assert.Equal(0, aplicador.Aplicar().Erros);
        File.Delete(manifesto);
        var coord = Path.Combine(_pasta, "hosts-acl-coordenacao.json");
        if (File.Exists(coord)) File.Delete(coord);

        // Descritores residuais parcialmente alterados: não satisfazem mais EhSddlServicoEndurecido/EstaHostsComAclEndurecida,
        // mas também não equivalem ao original preservado no backup.
        falso.SddlServico = "O:BAG:SYD:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCLCSWLOCRRC;;;BA)";
        falso.HostsEndurecido = false;
        falso.SddlHosts = "D:(A;;FA;;;SY)(A;;0x1200a9;;;BA)";

        var rev = aplicador.Reverter();
        Assert.True(rev.Alterou);
        Assert.Equal(0, rev.Erros);
        Assert.Equal(sddlSvcOriginal, falso.SddlServico);
        Assert.Equal(sddlHostsOriginal, falso.SddlHosts);
        Assert.False(File.Exists(backup));
    }

    [Theory]
    [InlineData("D:lixo")]
    [InlineData("O:SYD:P(A;;INVALID;;;SY)")]
    [InlineData("D:(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)lixo")]
    public void W08_R3_Item3_SddlSintaticamenteInvalidoContendoDDoisPontos_RejeitadoEQuarentenadoEmManifestoEBackup(string sddlInvalido)
    {
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)(A;;FA;;;SY)");

        var manifesto = Path.Combine(_pasta, "endurecimento-r3-3c-man.json");
        File.WriteAllText(manifesto, $$"""
            {
              "Versao": 2,
              "Ambiente": "Dev",
              "NomeServico": "FocoServicoDev",
              "SddlServicoOriginal": "{{sddlInvalido}}"
            }
            """);
        var aplicadorMan = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        aplicadorMan.Reverter();
        Assert.True(File.Exists(manifesto + ".corrompido"), $"Manifesto com '{sddlInvalido}' deveria ir para quarentena.");
        Assert.NotEqual(sddlInvalido, falso.SddlServico);

        var manifestoBk = Path.Combine(_pasta, "endurecimento-r3-3c-bk.json");
        var backup = Path.Combine(_pasta, "endurecimento-r3-3c-bk.backup.json");
        File.WriteAllText(backup, $$"""
            {
              "Versao": 2,
              "Ambiente": "Dev",
              "NomeServico": "FocoServicoDev",
              "SddlHostsOriginal": "{{sddlInvalido}}"
            }
            """);
        var aplicadorBk = new AplicadorEndurecimento(manifestoBk, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);
        aplicadorBk.Reverter();
        Assert.True(File.Exists(backup + ".corrompido"), $"Backup com '{sddlInvalido}' deveria ir para quarentena.");
        Assert.NotEqual(sddlInvalido, falso.SddlHosts);
    }

    [Fact]
    public void W08_R3_Item2_HandleExclusivoExternoNaTrava_PreservaEstadoNaContencaoERetenta()
    {
        var caminhoCoord = Path.Combine(_pasta, "hosts-acl-coordenacao-handle.json");
        var falso = new SistemaEndurecimentoFalso(SddlServicoOriginalExemplo, "D:AI(A;;FA;;;BA)(A;;FA;;;SY)");
        var manifesto = Path.Combine(_pasta, "endurecimento-r3-handle.json");
        var aplicador = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add, caminhoCoord)
        {
            TimeoutTravaCoordenacao = TimeSpan.FromMilliseconds(120)
        };

        Assert.Equal(0, aplicador.Aplicar().Erros);
        Assert.True(falso.HostsEndurecido);

        // Outro processo/handle segura a trava exclusiva do arquivo de coordenação durante a reversão
        using (new FileStream(caminhoCoord + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            var revTravado = aplicador.Reverter();
            Assert.True(revTravado.Erros > 0);
            Assert.True(falso.HostsEndurecido);
            Assert.True(falso.TarefaVigiaAtiva);
            Assert.True(File.Exists(caminhoCoord));
        }

        // Após liberar o handle, a retentativa conclui sem erros
        var revLivre = aplicador.Reverter();
        Assert.Equal(0, revLivre.Erros);
        Assert.False(falso.HostsEndurecido);
        Assert.False(falso.TarefaVigiaAtiva);
        Assert.False(File.Exists(caminhoCoord));
    }

    [Fact]
    public void W08_R3_Item4_DaclProcessoAtual_DesacopladaDoSddlServicoEChecaRetornoSetKernelObjectSecurity()
    {
        var metodoInterface = typeof(ISistemaEndurecimento).GetMethod("AplicarDaclProcessoAtual", [typeof(bool)]);
        Assert.NotNull(metodoInterface);

        // 1. SDDL do serviço já endurecido no SCM (ex.: processo recriado pelo SCM após taskkill/sc failure):
        // nova instância/PID deve aplicar DACL do processo, retentar em caso de falha e restaurar ao reverter.
        var sddlJaEndurecido = MontadorEndurecimento.SddlServicoEndurecido("O:BAG:SY" + SddlServicoOriginalExemplo);
        var falso = new SistemaEndurecimentoFalso(sddlJaEndurecido, "D:AI(A;;FA;;;BA)(A;;FA;;;SY)")
        {
            FalharAoEndurecerDaclProcesso = true
        };
        var manifesto = Path.Combine(_pasta, "endurecimento-r3-4.json");
        var aplicadorNovoPid = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add);

        var r1 = aplicadorNovoPid.Aplicar();
        Assert.True(r1.Erros > 0);
        Assert.False(falso.DaclProcessoEndurecida);

        falso.FalharAoEndurecerDaclProcesso = false;
        var r2 = aplicadorNovoPid.Aplicar();
        Assert.Equal(0, r2.Erros);
        Assert.True(falso.DaclProcessoEndurecida);
        Assert.Equal(1, falso.ChamadasAplicarDaclProcesso);

        // Mesmo objeto com PID diferente (simulando troca de processo) também aplica novamente
        var pidSimulado = Environment.ProcessId + 1000;
        var aplicadorOutroPid = new AplicadorEndurecimento(manifesto, ConfigServico.Dev, @"C:\Foco\Foco.Servico.exe", falso, _log.Add)
        {
            ObterPidAtual = () => pidSimulado
        };
        Assert.Equal(0, aplicadorOutroPid.Aplicar().Erros);
        Assert.Equal(2, falso.ChamadasAplicarDaclProcesso);

        // Reversão restaura DACL do processo atual
        Assert.Equal(0, aplicadorOutroPid.Reverter().Erros);
        Assert.False(falso.DaclProcessoEndurecida);

        // 2. Checagem explícita do retorno booleano de SetKernelObjectSecurity com handle inválido -> Win32Exception
        if (OperatingSystem.IsWindows())
            Assert.Throws<System.ComponentModel.Win32Exception>(() =>
                SistemaEndurecimentoWindows.AplicarDaclNoHandleProcesso(IntPtr.Zero, true));
    }

    private sealed class SistemaEndurecimentoFalso(string sddlServicoInicial, string sddlHostsInicial) : ISistemaEndurecimento
    {
        public string SddlServico { get; set; } = sddlServicoInicial;
        public string SddlHosts { get; set; } = sddlHostsInicial;
        public bool ExisteServico { get; set; } = true;
        public bool DaclProcessoEndurecida { get; set; }
        public int ChamadasAplicarDaclProcesso { get; private set; }
        public bool FalharAoEndurecerDaclProcesso { get; set; }
        public bool HostsEndurecido { get; set; }
        public bool SafeBootAtivo { get; set; }
        public bool SafeBootParcial { get; set; }
        public string? NomeSafeBoot { get; private set; }
        public bool TarefaVigiaAtiva { get; set; }
        public bool TarefaVigiaParcial { get; set; }
        public string? NomeTarefaVigia { get; private set; }
        public bool FalharAoAplicarSddlServico { get; set; }
        public bool FalharAoRestaurarSddlServico { get; set; }
        public bool FalharAoRestaurarSddlHosts { get; set; }
        public bool FalharAoRemoverSafeBoot { get; set; }
        public string? SddlServicoParcialNaReversao { get; set; }
        public string? SddlHostsParcialNaReversao { get; set; }
        public Action? AntesDeGravarServico { get; set; }
        public Action? AoAplicarAclHosts { get; set; }
        public int ChamadasAplicarAclHosts { get; private set; }
        public List<string> ServicosMutados { get; } = [];
        public List<string> TarefasMutadas { get; } = [];

        public bool ServicoExiste(string nomeServico) => ExisteServico;
        public string ObterSddlServico(string nomeServico) => SddlServico;
        public void AplicarSddlServico(string nomeServico, string sddl)
        {
            AntesDeGravarServico?.Invoke();
            ServicosMutados.Add(nomeServico);
            if (FalharAoAplicarSddlServico && MontadorEndurecimento.EhSddlServicoEndurecido(sddl))
                throw new InvalidOperationException("Falha simulada ao endurecer SDDL do serviço.");
            if (FalharAoRestaurarSddlServico && !MontadorEndurecimento.EhSddlServicoEndurecido(sddl))
                throw new InvalidOperationException("Falha simulada ao restaurar SDDL do serviço.");
            if (!MontadorEndurecimento.EhSddlServicoEndurecido(sddl) && SddlServicoParcialNaReversao is not null)
            {
                SddlServico = SddlServicoParcialNaReversao;
                return;
            }
            SddlServico = sddl;
        }
        public void AplicarDaclProcessoAtual(bool endurecer)
        {
            if (endurecer && FalharAoEndurecerDaclProcesso)
                throw new InvalidOperationException("Falha simulada em SetKernelObjectSecurity.");
            if (endurecer) ChamadasAplicarDaclProcesso++;
            DaclProcessoEndurecida = endurecer;
        }

        public string ObterSddlHosts() => SddlHosts;
        public bool EstaHostsComAclEndurecida() => HostsEndurecido;
        public void AplicarAclHostsEndurecida()
        {
            ChamadasAplicarAclHosts++;
            AoAplicarAclHosts?.Invoke();
            HostsEndurecido = true;
            SddlHosts = "D:P(A;;0x1200a9;;;BA)(A;;0x1200a9;;;BU)(A;;0x1200a9;;;AU)(A;;0x1200a9;;;IU)(A;;0x1200a9;;;NS)(A;;0x1200a9;;;LS)(A;;FA;;;SY)";
        }
        public void AplicarSddlHosts(string sddl)
        {
            if (FalharAoRestaurarSddlHosts)
                throw new InvalidOperationException("Falha simulada ao restaurar ACL do hosts.");
            HostsEndurecido = false;
            SddlHosts = SddlHostsParcialNaReversao ?? sddl;
        }

        public bool SafeBootExiste(string nomeServico) => SafeBootAtivo;
        public bool SafeBootPresenteOuParcial(string nomeServico) => SafeBootAtivo || SafeBootParcial;
        public void GarantirSafeBoot(string nomeServico) { ServicosMutados.Add(nomeServico); SafeBootAtivo = true; SafeBootParcial = false; NomeSafeBoot = nomeServico; }
        public void RemoverSafeBoot(string nomeServico)
        {
            ServicosMutados.Add(nomeServico);
            if (FalharAoRemoverSafeBoot)
                throw new InvalidOperationException("Falha simulada ao remover SafeBoot.");
            SafeBootAtivo = false;
            SafeBootParcial = false;
        }

        public bool TarefaVigiaExiste(string nomeTarefa, string caminhoExe) => TarefaVigiaAtiva;
        public bool TarefaVigiaPresenteOuParcial(string nomeTarefa) => TarefaVigiaAtiva || TarefaVigiaParcial;
        public void GarantirTarefaVigia(string nomeTarefa, string nomeServico, string caminhoExe) { TarefasMutadas.Add(nomeTarefa); TarefaVigiaAtiva = true; TarefaVigiaParcial = false; NomeTarefaVigia = nomeTarefa; }
        public bool IgnorarRemocao { get; set; }
        public void RemoverTarefaVigia(string nomeTarefa) { if (IgnorarRemocao) return; TarefasMutadas.Add(nomeTarefa); TarefaVigiaAtiva = false; TarefaVigiaParcial = false; }
    }

    private sealed class AcoesVigiaFalsas : IAcoesVigia
    {
        public bool ServicoExiste { get; set; }
        public bool ServicoRodando { get; set; }
        public bool Reinstalado { get; private set; }
        public bool Iniciado { get; private set; }
        public Action? AoInstalar { get; set; }

        public bool ExisteServico(string nomeServico) => ServicoExiste;
        public bool ServicoEstaRodando(string nomeServico) => ServicoRodando;
        public void InstalarServico(string nomeServico, string caminhoExe) { Reinstalado = true; ServicoExiste = true; AoInstalar?.Invoke(); }
        public void IniciarServico(string nomeServico) { Iniciado = true; ServicoRodando = true; }
    }
}

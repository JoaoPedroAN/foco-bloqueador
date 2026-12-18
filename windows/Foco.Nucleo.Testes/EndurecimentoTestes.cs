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

        // Ordem canônica: negações antes das permissões; nunca nega SY nem WD (Everyone inclui SYSTEM)
        var primeiroAllow = endurecido.IndexOf("(A;", StringComparison.Ordinal);
        Assert.True(primeiroAllow > 0);
        foreach (var sid in new[] { "BA", "BU", "AU", "IU" })
        {
            var aceDeny = $"(D;;DCWPDTSDWDWO;;;{sid})";
            var idx = endurecido.IndexOf(aceDeny, StringComparison.Ordinal);
            Assert.True(idx > 0 && idx < primeiroAllow, $"Deny para {sid} deve preceder Allow: {endurecido}");
        }
        Assert.DoesNotContain(";;;SY)", endurecido[..primeiroAllow]);
        Assert.DoesNotContain(";;;WD)", endurecido[..primeiroAllow]);
        Assert.Contains("(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)", endurecido);
        Assert.Contains("(A;;CCLCSWRPLOCRRC;;;BA)", endurecido);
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

        var regras = seg.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
        var sistema = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var usuarios = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        var autenticados = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);
        var interativos = new SecurityIdentifier(WellKnownSidType.InteractiveSid, null);

        var primeiroAllow = regras.FindIndex(r => r.AccessControlType == AccessControlType.Allow);
        Assert.True(primeiroAllow > 0);
        for (var i = 0; i < primeiroAllow; i++)
            Assert.Equal(AccessControlType.Deny, regras[i].AccessControlType);

        foreach (var sid in new[] { admins, usuarios, autenticados, interativos })
        {
            var deny = regras.Single(r => r.IdentityReference.Equals(sid) && r.AccessControlType == AccessControlType.Deny);
            Assert.True(deny.FileSystemRights.HasFlag(FileSystemRights.Write));
            Assert.True(deny.FileSystemRights.HasFlag(FileSystemRights.Delete));
            Assert.True(deny.FileSystemRights.HasFlag(FileSystemRights.ChangePermissions));
            Assert.True(deny.FileSystemRights.HasFlag(FileSystemRights.TakeOwnership));
            // Nunca negar leitura ou Synchronize, senão o DNS do Windows e navegadores param de ler o hosts.
            Assert.False(deny.FileSystemRights.HasFlag(FileSystemRights.ReadData));
            Assert.False(deny.FileSystemRights.HasFlag(FileSystemRights.Synchronize));
        }

        var allowSy = regras.Single(r => r.IdentityReference.Equals(sistema) && r.AccessControlType == AccessControlType.Allow);
        Assert.True(allowSy.FileSystemRights.HasFlag(FileSystemRights.FullControl));

        var allowAdmins = regras.Single(r => r.IdentityReference.Equals(admins) && r.AccessControlType == AccessControlType.Allow);
        Assert.True(allowAdmins.FileSystemRights.HasFlag(FileSystemRights.ReadAndExecute));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("false")]
    [InlineData("TRUE ")]
    [InlineData("1")]
    public void W08_Guardas_RecusamOperacoesReaisForaDoServicoOuActions(string? githubActions)
    {
        Assert.Throws<InvalidOperationException>(() =>
            new SistemaEndurecimentoWindows(permitirSistemaReal: false, valorGithubActions: githubActions));
        Assert.Throws<InvalidOperationException>(() =>
            VigiaServico.Executar(ConfigServico.Dev, permitirSistemaReal: false, valorGithubActions: githubActions, ehSystem: false));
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
        Assert.False(falso.TarefaVigiaAtiva);
        Assert.True(File.Exists(manifesto));

        falso.FalharAoRestaurarSddlServico = false;
        var rev2 = aplicador.Reverter();
        Assert.Equal(0, rev2.Erros);
        Assert.Equal(SddlServicoOriginalExemplo, falso.SddlServico);
        Assert.False(File.Exists(manifesto));
    }

    [Fact]
    public void W08_MotorServico_SobreposicaoSessaoEAgendaH4_MantemEndurecimentoAteFimDeAmbos()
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

        // Fora de bloqueio: não reinstala nem religa
        var rFora = VigiaServico.Executar(cfg, @"C:\Foco\Foco.Servico.exe", acoes,
            new Relogios(_mono, _sistema, _rede), Limites.Dev, permitirSistemaReal: true);
        Assert.False(rFora.Agiu);
        Assert.False(acoes.Reinstalado);
        Assert.False(acoes.Iniciado);

        // Sessão ativa no disco + serviço deletado -> reinstala e inicia
        var sessao = Sessao.Iniciar(TimeSpan.FromMinutes(3), new Relogios(_mono, _sistema, _rede), Limites.Dev).Sessao!;
        new RepositorioSessao(Path.Combine(_pasta, "sessao.json")).Salvar(sessao.GerarEstado());

        var rAtivo = VigiaServico.Executar(cfg, @"C:\Foco\Foco.Servico.exe", acoes,
            new Relogios(_mono, _sistema, _rede), Limites.Dev, permitirSistemaReal: true);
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
        var agoraLocal = _rede.Hora!.Value.ToLocalTime();
        var agenda = new Agenda([new Horario([1, 2, 3, 4, 5, 6, 7],
            agoraLocal.AddMinutes(-5).ToString("HH:mm"),
            agoraLocal.AddMinutes(25).ToString("HH:mm"), true)]);
        new RepositorioAgenda(Path.Combine(_pasta, "agenda.json")).Salvar(new RegistroAgenda(agenda, _rede.Hora.Value, false));

        var r = VigiaServico.Executar(cfg, @"C:\Foco\Foco.Servico.exe", acoes, rel, Limites.Dev, permitirSistemaReal: true);
        Assert.True(r.BloqueioAtivo);
        Assert.True(r.Agiu);
        Assert.False(acoes.Reinstalado);
        Assert.True(acoes.Iniciado);
    }

    private sealed class SistemaEndurecimentoFalso(string sddlServicoInicial, string sddlHostsInicial) : ISistemaEndurecimento
    {
        public string SddlServico { get; set; } = sddlServicoInicial;
        public string SddlHosts { get; set; } = sddlHostsInicial;
        public bool HostsEndurecido { get; set; }
        public bool SafeBootAtivo { get; set; }
        public string? NomeSafeBoot { get; private set; }
        public bool TarefaVigiaAtiva { get; set; }
        public string? NomeTarefaVigia { get; private set; }
        public bool FalharAoAplicarSddlServico { get; set; }
        public bool FalharAoRestaurarSddlServico { get; set; }

        public string ObterSddlServico(string nomeServico) => SddlServico;
        public void AplicarSddlServico(string nomeServico, string sddl)
        {
            if (FalharAoAplicarSddlServico && MontadorEndurecimento.EhSddlServicoEndurecido(sddl))
                throw new InvalidOperationException("Falha simulada ao endurecer SDDL do serviço.");
            if (FalharAoRestaurarSddlServico && !MontadorEndurecimento.EhSddlServicoEndurecido(sddl))
                throw new InvalidOperationException("Falha simulada ao restaurar SDDL do serviço.");
            SddlServico = sddl;
        }

        public string ObterSddlHosts() => SddlHosts;
        public bool EstaHostsComAclEndurecida() => HostsEndurecido;
        public void AplicarAclHostsEndurecida()
        {
            HostsEndurecido = true;
            SddlHosts = "D:P(D;;DCLCRPCRSDWDWO;;;BA)(A;;FA;;;SY)";
        }
        public void AplicarSddlHosts(string sddl)
        {
            HostsEndurecido = false;
            SddlHosts = sddl;
        }

        public bool SafeBootExiste(string nomeServico) => SafeBootAtivo;
        public void GarantirSafeBoot(string nomeServico) { SafeBootAtivo = true; NomeSafeBoot = nomeServico; }
        public void RemoverSafeBoot(string nomeServico) { SafeBootAtivo = false; }

        public bool TarefaVigiaExiste(string nomeTarefa, string caminhoExe) => TarefaVigiaAtiva;
        public void GarantirTarefaVigia(string nomeTarefa, string nomeServico, string caminhoExe) { TarefaVigiaAtiva = true; NomeTarefaVigia = nomeTarefa; }
        public void RemoverTarefaVigia(string nomeTarefa) { TarefaVigiaAtiva = false; }
    }

    private sealed class AcoesVigiaFalsas : IAcoesVigia
    {
        public bool ServicoExiste { get; set; }
        public bool ServicoRodando { get; set; }
        public bool Reinstalado { get; private set; }
        public bool Iniciado { get; private set; }

        public bool ExisteServico(string nomeServico) => ServicoExiste;
        public bool ServicoEstaRodando(string nomeServico) => ServicoRodando;
        public void InstalarServico(string nomeServico, string caminhoExe) { Reinstalado = true; ServicoExiste = true; }
        public void IniciarServico(string nomeServico) { Iniciado = true; ServicoRodando = true; }
    }
}

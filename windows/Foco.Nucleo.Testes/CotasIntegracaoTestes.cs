using System.Text.Json;
using Foco.Nucleo.Cotas;
using Foco.Nucleo.Dns;
using Foco.Nucleo.Testes.Falsos;
using Foco.Servico;
using Foco.Servico.Dns;

namespace Foco.Nucleo.Testes;

public sealed class CotasIntegracaoTestes : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "foco-cotas-int-" + Guid.NewGuid().ToString("N"));
    private readonly string _hosts;
    private readonly MonotonicoFalso _mono = new(TimeSpan.FromHours(1));
    private readonly SistemaFalso _sistema = new();
    private readonly RedeFalsa _rede = new();
    private readonly DateTimeOffset _t0 = new(2026, 12, 23, 15, 0, 0, TimeSpan.Zero);

    public CotasIntegracaoTestes()
    {
        Directory.CreateDirectory(_pasta);
        _hosts = Path.Combine(_pasta, "hosts");
        File.WriteAllText(_hosts, "127.0.0.1 localhost\r\n");
        _rede.Hora = _sistema.AgoraUtc = _t0;
    }

    public void Dispose() { try { Directory.Delete(_pasta, true); } catch { } }

    private MotorServico NovoMotor(IServidorDnsLocal? dns = null, Action? atualizarRede = null, Func<ListaBloqueio>? listaPadrao = null) =>
        new(_pasta,
            new AplicadorHosts(_hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { }),
            new Relogios(_mono, _sistema, _rede),
            Limites.Producao,
            listaPadrao ?? (() => ListaPadrao.Carregar(false)),
            _ => { },
            atualizarRede: atualizarRede,
            servidorDns: dns,
            fusoCotas: () => TimeZoneInfo.CreateCustomTimeZone("utc-3", TimeSpan.FromHours(-3), "utc-3", "utc-3"));

    private static JsonElement Ler(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void Dns_PornografiaESafeSearchSempreVencemCota_ESemBloquearGoogleOuBing()
    {
        var lista = ListaPadrao.Carregar(false);
        var porno = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "porno-externo.example" };
        // Mesmo sob ExcecoesCotaAtivas adulteradas em memória contendo domínios proibidos + instagram.com
        var excecoesAdulteradas = new ExcecoesCotaAtivas(
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "instagram.com", "cdninstagram.com", "pornhub.com", "porno-externo.example",
                "www.google.com", "google.com", "www.bing.com", "bing.com",
            },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.Ordinal));

        var regras = new RegrasFiltroDns(lista, porno, lista, excecoesAdulteradas);

        // Cota legítima funciona e mantém Cloudflare for Families (1.1.1.3) ativo!
        var dInsta = regras.Decidir("www.instagram.com");
        Assert.Equal(AcaoFiltroDns.RepassarUpstream, dInsta.Acao);
        Assert.True(dInsta.ModoFamilia);

        // Outro item bloqueado continua bloqueado
        Assert.Equal(AcaoFiltroDns.Bloquear, regras.Decidir("youtube.com").Acao);

        // Pornografia SEMPRE bloqueada (hard-block) antes de qualquer cota
        Assert.Equal(AcaoFiltroDns.Bloquear, regras.Decidir("pornhub.com").Acao);
        Assert.Equal(AcaoFiltroDns.Bloquear, regras.Decidir("sub.porno-externo.example").Acao);

        // Emenda 1: SafeSearch redireciona e Google/Bing NUNCA levam NXDOMAIN/Bloquear
        var dGoogleWww = regras.Decidir("www.google.com");
        Assert.Equal(AcaoFiltroDns.RedirecionarBuscaSegura, dGoogleWww.Acao);
        Assert.Equal("forcesafesearch.google.com", dGoogleWww.DestinoRedirecionamento);
        Assert.True(dGoogleWww.ModoFamilia);

        var dBingWww = regras.Decidir("www.bing.com");
        Assert.Equal(AcaoFiltroDns.RedirecionarBuscaSegura, dBingWww.Acao);
        Assert.Equal("strict.bing.com", dBingWww.DestinoRedirecionamento);

        Assert.Equal(AcaoFiltroDns.RepassarUpstream, regras.Decidir("google.com").Acao);
        Assert.Equal(AcaoFiltroDns.RepassarUpstream, regras.Decidir("bing.com").Acao);
    }

    [Fact]
    public void MonitorProcessos_CotaLiberaTelegram_MasNuncaLiberaAppPornografia()
    {
        var lista = ListaPadrao.Carregar(false)
            .ComItem(ItemLista.Criar(TipoItem.ProcessoWindows, "xvideos.exe")!);
        var telId = new IdentidadeProcesso(100, _t0, "telegram.exe", @"C:\Apps\telegram.exe", null, 1, "S-1-5-21-1", false);
        var pornId = new IdentidadeProcesso(101, _t0, "xvideos.exe", @"C:\Apps\xvideos.exe", null, 1, "S-1-5-21-1", false);

        var excecoes = new ExcecoesCotaAtivas(
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "telegram.exe", "xvideos.exe" },
            new HashSet<string>(StringComparer.Ordinal));

        Assert.Null(MonitorProcessos.IdentificarAlvo(telId, lista, excecoes));
        Assert.Equal("xvideos.exe", MonitorProcessos.IdentificarAlvo(pornId, lista, excecoes));
        Assert.Equal("telegram.exe", MonitorProcessos.IdentificarAlvo(telId, lista, ExcecoesCotaAtivas.Vazia));
    }

    [Fact]
    public void MotorEPipe_CotaLiberaHostsExtensaoEProcessos_EExpirarRebloqueiaImediato()
    {
        var dns = new ServidorDnsFalso();
        var motor = NovoMotor(dns);
        var proc = new ProcessadorComandos(motor, tempo: _mono);

        // Fora de bloqueio: configura cota de 2 min para instagram e 1 min para telegram.exe
        var salvar = Ler(proc.Executar("""
            {"cmd":"salvar-cotas","regras":[
                {"tipo":"grupo","alvo":"instagram","minutosDiarios":2},
                {"tipo":"processo","alvo":"telegram.exe","minutosDiarios":1}
            ]}
            """));
        Assert.True(salvar.GetProperty("ok").GetBoolean(), salvar.ToString());

        // Recusa pornografia e SafeSearch pelo pipe
        var porno = Ler(proc.Executar("""{"cmd":"salvar-cotas","regras":[{"tipo":"grupo","alvo":"pornografia","minutosDiarios":5}]}"""));
        Assert.False(porno.GetProperty("ok").GetBoolean());
        Assert.Equal("pornografia_proibida", porno.GetProperty("erro").GetString());

        var safe = Ler(proc.Executar("""{"cmd":"salvar-cotas","regras":[{"tipo":"dominio","alvo":"www.google.com","minutosDiarios":5}]}"""));
        Assert.False(safe.GetProperty("ok").GetBoolean());
        Assert.Equal("pornografia_proibida", safe.GetProperty("erro").GetString());

        // Inicia sessão de 30 min
        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(30)).Aceita);
        Assert.Contains("instagram.com", File.ReadAllText(_hosts));
        Assert.Contains("youtube.com", File.ReadAllText(_hosts));
        Assert.Contains("telegram.exe", Ler(proc.Executar("""{"cmd":"ler-processos-efetivos"}""")).GetProperty("processos").EnumerateArray().Select(e => e.GetString()));

        // Durante bloqueio: recusa criar nova cota ou aumentar existente
        var aumento = Ler(proc.Executar("""{"cmd":"salvar-cotas","regras":[{"tipo":"grupo","alvo":"instagram","minutosDiarios":5}]}"""));
        Assert.False(aumento.GetProperty("ok").GetBoolean());
        Assert.Equal("bloqueio_ativo", aumento.GetProperty("erro").GetString());

        // Ativa cota do Instagram e do Telegram
        Assert.True(Ler(proc.Executar("""{"cmd":"ativar-cota","tipo":"grupo","alvo":"instagram"}""")).GetProperty("ok").GetBoolean());
        Assert.True(Ler(proc.Executar("""{"cmd":"ativar-cota","tipo":"processo","alvo":"telegram.exe"}""")).GetProperty("ok").GetBoolean());

        // Hosts, DNS, estado-extensao e processos efetivos refletem a exceção imediatamente
        var hostsAtivo = File.ReadAllText(_hosts);
        Assert.DoesNotContain("instagram.com", hostsAtivo);
        Assert.DoesNotContain("cdninstagram.com", hostsAtivo);
        Assert.Contains("youtube.com", hostsAtivo);

        var ext = Ler(proc.Executar("""{"cmd":"estado-extensao","navegador":"chrome"}"""));
        Assert.True(ext.GetProperty("ok").GetBoolean());
        var domsExt = ext.GetProperty("dominiosBloqueados").EnumerateArray().Select(e => e.GetString()).ToArray();
        Assert.DoesNotContain("instagram.com", domsExt);
        Assert.Contains("youtube.com", domsExt);

        var procs = Ler(proc.Executar("""{"cmd":"ler-processos-efetivos"}""")).GetProperty("processos").EnumerateArray().Select(e => e.GetString()).ToArray();
        Assert.DoesNotContain("telegram.exe", procs);

        Assert.Equal(AcaoFiltroDns.RepassarUpstream, dns.UltimasRegras!.Decidir("instagram.com").Acao);
        Assert.Equal(AcaoFiltroDns.Bloquear, dns.UltimasRegras!.Decidir("pornhub.com").Acao);

        // Avança 60 s -> telegram.exe esgota (1 min) e rebloqueia; instagram segue liberado (restam 60 s)
        _mono.Avancar(TimeSpan.FromSeconds(60));
        _rede.Hora = _t0.AddSeconds(60);
        motor.AvancarCotas();

        procs = Ler(proc.Executar("""{"cmd":"ler-processos-efetivos"}""")).GetProperty("processos").EnumerateArray().Select(e => e.GetString()).ToArray();
        Assert.Contains("telegram.exe", procs);
        Assert.DoesNotContain("instagram.com", File.ReadAllText(_hosts));

        // Avança +60 s -> instagram esgota (2 min) e rebloqueia imediatamente no hosts, DNS e extensão
        _mono.Avancar(TimeSpan.FromSeconds(60));
        _rede.Hora = _t0.AddSeconds(120);
        motor.AvancarCotas();

        Assert.Contains("instagram.com", File.ReadAllText(_hosts));
        Assert.Equal(AcaoFiltroDns.Bloquear, dns.UltimasRegras!.Decidir("instagram.com").Acao);
        ext = Ler(proc.Executar("""{"cmd":"estado-extensao","navegador":"chrome"}"""));
        Assert.Contains("instagram.com", ext.GetProperty("dominiosBloqueados").EnumerateArray().Select(e => e.GetString()));

        // Nova ativação no mesmo dia é recusada
        var esgotada = Ler(proc.Executar("""{"cmd":"ativar-cota","tipo":"grupo","alvo":"instagram"}"""));
        Assert.False(esgotada.GetProperty("ok").GetBoolean());
        Assert.Equal("cota_esgotada", esgotada.GetProperty("erro").GetString());
    }

    [Fact]
    public void CotasJsonCorrompido_FailClosedEQuarentena()
    {
        File.WriteAllText(Path.Combine(_pasta, "cotas.json"), "{ corrompido !!!");
        var motor = NovoMotor();
        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(10)).Aceita);
        var resumo = motor.LerCotas();
        Assert.Empty(resumo.Itens);
        Assert.True(File.Exists(Path.Combine(_pasta, "cotas.json.corrompida")));
        Assert.Contains("instagram.com", File.ReadAllText(_hosts));
    }

    [Fact]
    public void RegressaoQa1_LerCotasNoSegundoDaExpiracaoAntesDeAvancarCotas_RebloqueiaHostsEDnsImediato()
    {
        var dns = new ServidorDnsFalso();
        var motor = NovoMotor(dns);
        Assert.True(motor.SalvarCotas([new RegraCota(TipoAlvoCota.Grupo, "instagram", 1)]).Ok);
        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(30)).Aceita);
        Assert.True(motor.AtivarCota(TipoAlvoCota.Grupo, "instagram").Ok);

        Assert.DoesNotContain("instagram.com", File.ReadAllText(_hosts));
        Assert.Equal(AcaoFiltroDns.RepassarUpstream, dns.UltimasRegras!.Decidir("instagram.com").Acao);

        // Avança exatamente 60 s e chama LerCotas() ANTES de AvancarCotas() (simulando polling 1 s do WPF)
        _mono.Avancar(TimeSpan.FromSeconds(60));
        _rede.Hora = _t0.AddSeconds(60);
        var resumo = motor.LerCotas();

        var item = Assert.Single(resumo.Itens);
        Assert.False(item.EmUso);
        Assert.Equal(0, item.RestanteSegundos);
        // Hosts, DNS e estado-extensao já devem estar rebloqueados imediatamente, sem esperar Tick() de 5 s!
        Assert.Contains("instagram.com", File.ReadAllText(_hosts));
        Assert.Equal(AcaoFiltroDns.Bloquear, dns.UltimasRegras!.Decidir("instagram.com").Acao);
        Assert.Contains("instagram.com", motor.DominiosEfetivamenteBloqueados());
    }

    [Fact]
    public void RegressaoQa2_AntiEmpilhamentoRecusaDominioESubdominio()
    {
        var motor = NovoMotor();
        var r1 = motor.SalvarCotas([
            new RegraCota(TipoAlvoCota.Dominio, "exemplo.com", 10),
            new RegraCota(TipoAlvoCota.Dominio, "sub.exemplo.com", 10),
        ]);
        Assert.False(r1.Ok);
        Assert.Equal("cota_sobreposta", r1.CodigoErro);

        var r2 = motor.SalvarCotas([
            new RegraCota(TipoAlvoCota.Dominio, "sub.exemplo.com", 10),
            new RegraCota(TipoAlvoCota.Dominio, "exemplo.com", 10),
        ]);
        Assert.False(r2.Ok);
        Assert.Equal("cota_sobreposta", r2.CodigoErro);
    }

    [Fact]
    public void RegressaoQa3_GrupoPornografiaCustomizadoRecusaSubdominioERedirecionamento()
    {
        var baseLista = ListaPadrao.Carregar(false);
        var grupoCustom = new GrupoBloqueio
        {
            Id = "filtro-extra",
            Nome = "Filtro Adulto Extra",
            Ativo = true,
            Dominios = ["custom-adulto.example"],
            Redirecionamentos = [new Redirecionamento("busca.exemplo.com", "strict.bing.com")],
        };
        var lista = new ListaBloqueio { Versao = baseLista.Versao, Grupos = [.. baseLista.Grupos, grupoCustom] };
        var motor = NovoMotor(listaPadrao: () => lista);

        var rSub = motor.SalvarCotas([new RegraCota(TipoAlvoCota.Dominio, "sub.custom-adulto.example", 10)]);
        Assert.False(rSub.Ok);
        Assert.Equal("pornografia_proibida", rSub.CodigoErro);

        var rRedir = motor.SalvarCotas([new RegraCota(TipoAlvoCota.Dominio, "busca.exemplo.com", 10)]);
        Assert.False(rRedir.Ok);
        Assert.Equal("pornografia_proibida", rRedir.CodigoErro);
    }

    [Fact]
    public void RegressaoQa3_BootOfflineComCotaSemRede_ReconciliarChamaAtualizarRedeEResetaNoDiaSeguinte()
    {
        // Grava cota esgotada offline no dia 23/12 (sem sessão e sem agenda)
        _rede.Hora = null;
        _sistema.AgoraUtc = _t0;
        var motor1 = NovoMotor();
        Assert.True(motor1.SalvarCotas([new RegraCota(TipoAlvoCota.Grupo, "instagram", 1)]).Ok);
        Assert.True(motor1.IniciarSessao(TimeSpan.FromMinutes(5)).Aceita);
        Assert.True(motor1.AtivarCota(TipoAlvoCota.Grupo, "instagram").Ok);
        _mono.Avancar(TimeSpan.FromMinutes(6));
        motor1.Tick(); // sessão terminou, cota consumiu 60 s (esgotada), semRedeNoDia=true

        // Reinicia no dia seguinte offline: _rede.Hora começa null, mas atualizarRede traz a hora real do dia seguinte
        var consultasRede = 0;
        var proximoDiaUtc = new DateTimeOffset(2026, 12, 24, 15, 0, 0, TimeSpan.Zero);
        var motor2 = NovoMotor(atualizarRede: () =>
        {
            consultasRede++;
            _rede.Hora = proximoDiaUtc;
        });
        motor2.Tick();

        Assert.True(consultasRede >= 1, "Reconciliar deveria solicitar hora da rede quando cotas.SemRedeNoDia == true.");
        var item = Assert.Single(motor2.LerCotas().Itens);
        Assert.Equal(0, item.ConsumidoSegundos);
        Assert.Equal(60, item.RestanteSegundos);
    }

    private sealed class ServidorDnsFalso : IServidorDnsLocal
    {
        public bool EstaAtivo { get; private set; }
        public bool FalhaEncaminhamento => false;
        public RegrasFiltroDns? UltimasRegras { get; private set; }
        public void AtualizarRegras(RegrasFiltroDns regras) => UltimasRegras = regras;
        public void GarantirIniciado() => EstaAtivo = true;
        public void Parar() => EstaAtivo = false;
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

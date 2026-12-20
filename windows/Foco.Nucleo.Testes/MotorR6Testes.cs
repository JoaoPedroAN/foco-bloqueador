using System.Text.Json;
using Foco.Nucleo.Dns;
using Foco.Nucleo.Testes.Falsos;
using Foco.Servico;
using Foco.Servico.Dns;

namespace Foco.Nucleo.Testes;

// Só o diretório temporário, relógios injetados e uma placa em memória.
public sealed class MotorR6Testes : IDisposable
{
    static readonly DateTimeOffset Inicio = new DateTimeOffset(new DateTime(2026, 12, 20, 21, 50, 0, DateTimeKind.Local)).ToUniversalTime();
    static readonly TimeSpan Dez = TimeSpan.FromMinutes(10);
    static readonly Horario Janela = new([7], "21:50", "22:00", true);
    readonly string pasta = Directory.CreateTempSubdirectory("foco-r6-").FullName;
    readonly MonotonicoFalso mono = new(TimeSpan.Zero);
    readonly SistemaFalso sistema = new() { AgoraUtc = Inicio };
    readonly RedeFalsa rede = new() { Hora = Inicio };
    readonly List<string> log = [];
    string Arquivo(string nome) => Path.Combine(pasta, nome);
    string Hosts => File.ReadAllText(Arquivo("hosts"));
    public MotorR6Testes() => File.WriteAllText(Arquivo("hosts"), "# original");
    public void Dispose() => Directory.Delete(pasta, true);

    MotorServico Novo(Action? limpar = null, Servidor? servidor = null, Placa? placa = null, Action<string>? registrar = null) =>
        new(pasta, new AplicadorHosts(Arquivo("hosts"), Arquivo("bk"), new MontadorHosts(MarcadoresHosts.Producao), limpar ?? (() => { })),
            new(mono, sistema, rede), Limites.Producao, () => ListaPadrao.Carregar(false), registrar ?? log.Add,
            servidorDns: servidor, dnsRede: placa == null ? null : new AplicadorDnsRede(Arquivo("dns-manifesto.json"),
                ConfigServico.Producao with { PastaDados = pasta }, Arquivo("servico.exe"), placa, caminhoCoordenacao: Arquivo("coord.json")));

    void Avancar(TimeSpan tempo)
    {
        mono.Avancar(tempo);
        rede.Hora += tempo;
        sistema.AgoraUtc += tempo;
    }

    [Theory, InlineData(true), InlineData(false)]
    public void FimAntesDoTickImpedeNovoInicioEJanelaImediata(bool agendada)
    {
        var m = Novo();
        if (agendada) Assert.Null(m.AlterarAgenda([Janela]));
        else Assert.True(m.IniciarSessao(Dez).Aceita);
        Avancar(Dez);
        Assert.False(m.Status().Ativa);
        Assert.Contains("instagram.com", Hosts);
        Assert.Contains("limpeza", m.Status().Pendencias);
        Assert.Equal("recuperacao_pendente", m.IniciarSessao(Dez).Motivo);
        Assert.NotNull(m.AlterarAgenda([Janela with { Fim = "22:30" }]));
        m.Tick();
        Assert.Equal("# original", Hosts);
        Assert.Empty(m.Status().Pendencias);
        Assert.True(m.IniciarSessao(Dez).Aceita);
    }

    [Fact]
    public async Task StatusDuranteLimpezaNaoEsperaNemAnunciaSucesso()
    {
        var entrou = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var liberar = new ManualResetEventSlim();
        var m = Novo(() =>
        {
            if (mono.Agora == TimeSpan.Zero) return;
            entrou.TrySetResult();
            liberar.Wait(TimeSpan.FromSeconds(10));
        });
        Assert.True(m.IniciarSessao(Dez).Aceita);
        Avancar(Dez);
        var ciclo = Task.Run(m.Tick);
        try
        {
            await entrou.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var s = await Task.Run(m.Status).WaitAsync(TimeSpan.FromSeconds(1));
            Assert.False(s.Ativa);
            Assert.Contains("limpeza", s.Pendencias);
        }
        finally { liberar.Set(); await ciclo; }
        Assert.Empty(m.Status().Pendencias);
    }

    [Fact]
    public void ReinicioAposPrazoAindaExigeConferencia()
    {
        Assert.True(Novo().IniciarSessao(Dez).Aceita);
        Avancar(Dez);
        var outro = Novo();
        Assert.False(outro.Status().Ativa);
        Assert.Equal("recuperacao_pendente", outro.IniciarSessao(Dez).Motivo);
        outro.Tick();
        Assert.Empty(outro.Status().Pendencias);
        rede.Hora = null;
        Assert.False(Novo().Status().Ativa);
    }

    [Fact]
    public void FalhaPersistenteNosDoisArquivosNaoImpedeDevolucaoNemAutorizaNovoCiclo()
    {
        var placa = new Placa();
        using var servidor = new Servidor();
        var m = Novo(servidor: servidor, placa: placa);
        Assert.Null(m.AlterarAgenda([Janela]));
        Assert.True(m.IniciarSessao(Dez).Aceita);
        Assert.False(placa.Atual.Ipv4Dhcp);
        Avancar(Dez);
        using (File.Open(Arquivo("sessao.json.tmp"), FileMode.Create, FileAccess.Write, FileShare.None))
        using (File.Open(Arquivo("agenda.json.tmp"), FileMode.Create, FileAccess.Write, FileShare.None))
        {
            for (var i = 0; i < 2; ++i)
            {
                Assert.Throws<IOException>(m.Tick);
                Assert.Equal("# original", Hosts);
                Assert.False(servidor.EstaAtivo || placa.Firewall);
                Assert.True(placa.Atual.Ipv4Dhcp);
                Assert.Contains("sessão", m.Status().Pendencias);
                Assert.Contains("agenda", m.Status().Pendencias);
                Assert.Equal("recuperacao_pendente", m.IniciarSessao(Dez).Motivo);
            }
        }
        m.Tick();
        Assert.Empty(m.Status().Pendencias);
        Assert.Equal(Inicio + Dez, new RepositorioAgenda(Arquivo("agenda.json")).Carregar()!.UltimaHora);
        rede.Hora = null;
        Assert.False(Novo().Status().Ativa);
    }

    [Fact]
    public void FimManualEmJanelaContinuaBloqueandoMasGravacaoDoZeroEObrigatoria()
    {
        var m = Novo();
        Assert.Null(m.AlterarAgenda([Janela with { Inicio = "22:00", Fim = "23:00" }]));
        Assert.Equal(Inicio.AddMinutes(70), m.IniciarSessao(TimeSpan.FromMinutes(20)).Status.FimUtc);
        Avancar(TimeSpan.FromMinutes(20));
        using (File.Open(Arquivo("sessao.json.tmp"), FileMode.Create, FileAccess.Write, FileShare.None))
        {
            Assert.Throws<IOException>(m.Tick);
            Assert.True(m.Status().SoAgenda);
            Assert.Contains("instagram.com", Hosts);
            Assert.Contains("sessão", m.Status().Pendencias);
            Assert.False(m.IniciarSessao(Dez).Aceita);
        }
        m.Tick();
        Assert.Empty(m.Status().Pendencias);
        rede.Hora = null;
        Assert.True(Novo().Status().SoAgenda);
    }

    [Theory, InlineData("agenda.json"), InlineData("sessao.json")]
    public void TravaNoBootPreservaHostsDevolveRedeESinalizaAteReconciliar(string nome)
    {
        var placa = new Placa();
        using var servidor = new Servidor();
        var m = Novo(servidor: servidor, placa: placa);
        Assert.Null(m.AlterarAgenda([Janela]));
        Assert.True(m.IniciarSessao(Dez).Aceita);
        var original = File.ReadAllBytes(Arquivo(nome));
        servidor.Parar();
        var outro = Novo(servidor: servidor, placa: placa);
        using (File.Open(Arquivo(nome), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(outro.Tick);
            Assert.True(placa.Atual.Ipv4Dhcp);
            Assert.False(placa.Firewall);
            Assert.Contains("instagram.com", Hosts);
            Assert.NotEmpty(outro.Status().Pendencias);
        }
        Assert.Equal(original, File.ReadAllBytes(Arquivo(nome)));
        outro.Tick();
        Assert.True(outro.Status().Ativa);
        Assert.Empty(outro.Status().Pendencias);
        Assert.False(placa.Atual.Ipv4Dhcp);
        Avancar(Dez);
        outro.Tick();
        Assert.True(placa.Atual.Ipv4Dhcp);
        Assert.Equal("# original", Hosts);
    }

    [Theory, InlineData("{"), InlineData("{}"), InlineData("null")]
    public void AgendaIlegivelComBloqueioAnteriorNaoViraAgendaVazia(string conteudo)
    {
        var placa = new Placa();
        using var servidor = new Servidor();
        Assert.Null(Novo(servidor: servidor, placa: placa).AlterarAgenda([Janela]));
        var caminho = Arquivo("agenda.json");
        var valido = File.ReadAllBytes(caminho);
        File.WriteAllText(caminho, conteudo);
        servidor.Parar();
        var outro = Novo(servidor: servidor, placa: placa);
        Assert.ThrowsAny<IOException>(outro.Tick);
        Assert.Contains("agenda", outro.Status().Pendencias);
        Assert.Contains("instagram.com", Hosts);
        Assert.Equal(conteudo, File.ReadAllText(caminho));
        Assert.True(placa.Atual.Ipv4Dhcp);
        Assert.False(placa.Firewall);
        File.WriteAllBytes(caminho, valido);
        outro.Tick();
        Assert.True(outro.Status().SoAgenda);
        Avancar(Dez);
        outro.Tick();
        Assert.Equal("# original", Hosts);
        Assert.Empty(outro.Status().Pendencias);
    }

    [Theory, InlineData(true), InlineData(false)]
    public void PrazoImpossivelPreservaVigenteMesmoSemPoderRegravar(bool futuro)
    {
        var caminho = Arquivo("agenda.json");
        var ruim = new RegistroAgenda(new([Janela], [], futuro ? DateTimeOffset.MaxValue : DateTimeOffset.MinValue), Inicio, false);
        File.WriteAllText(caminho, JsonSerializer.Serialize(ruim));
        var m = Novo();
        using (File.Open(caminho + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
        {
            m.Tick();
            Assert.True(m.Status().SoAgenda);
            Assert.Contains("agenda", m.Status().Pendencias);
            Assert.Contains("instagram.com", Hosts);
            Avancar(Dez);
            m.Tick();
            Assert.Equal("# original", Hosts);
            Assert.Contains("agenda", m.Status().Pendencias);
        }
        m.Tick();
        Assert.Empty(m.Status().Pendencias);
        Assert.Single(Novo().LerAgenda().Horarios);
        Assert.Null(Novo().LerAgenda().Pendente);
        Assert.Equal(JsonSerializer.Serialize(ruim), File.ReadAllText(caminho + ".corrompida"));
    }

    [Theory, InlineData(-1), InlineData(0), InlineData(1441)]
    public void PrazoForaDaFaixaDeUmDiaNaoRemoveHorarioVigente(int minutos)
    {
        var arquivo = Arquivo("agenda.json");
        var invalido = new RegistroAgenda(new([Janela], [], Inicio.AddMinutes(minutos)), Inicio, false);
        var original = JsonSerializer.Serialize(invalido);
        File.WriteAllText(arquivo, original);
        var motor = Novo();
        motor.Tick();
        Assert.True(motor.Status().SoAgenda);
        Assert.Null(motor.LerAgenda().Pendente);
        Assert.Equal(original, File.ReadAllText(arquivo + ".corrompida"));
    }

    [Fact]
    public void UltimaHoraExtremaNaoChegaAoCalculoDeJanela()
    {
        var caminho = Arquivo("agenda.json");
        var ruim = new RegistroAgenda(new([Janela]), DateTimeOffset.MaxValue, false);
        File.WriteAllText(caminho, JsonSerializer.Serialize(ruim));
        Assert.ThrowsAny<JsonException>(() => new RepositorioAgenda(caminho).Carregar());
        rede.Hora = null;
        var m = Novo();
        Assert.Contains("agenda", m.Status().Pendencias);
        rede.Hora = Inicio;
        m.Tick();
        Assert.True(m.Status().SoAgenda);
        Assert.Equal(Inicio, new RepositorioAgenda(caminho).Carregar()!.UltimaHora);
    }

    [Theory, InlineData("sessao.json"), InlineData("lista.json"), InlineData("agenda.json")]
    public void TravaTransitoriaNaGravacaoRepeteComEtapaETempo(string nome)
    {
        FileStream? trava = File.Open(Arquivo(nome + ".tmp"), FileMode.Create, FileAccess.Write, FileShare.None);
        using (trava)
        {
            var m = Novo(registrar: texto =>
            {
                log.Add(texto);
                if (texto.Contains("Retentativa")) trava.Dispose();
            });
            switch (nome)
            {
                case "agenda.json": Assert.Null(m.AlterarAgenda([Janela])); break;
                case "lista.json": Assert.True(m.AdicionarALista(new(TipoItem.Dominio, "teste.example")).Aceita); break;
                default: Assert.True(m.IniciarSessao(Dez).Aceita); break;
            }
        }
        Assert.Contains(log, linha => linha.Contains("gravar") && linha.Contains("ms") && linha.Contains("Retentativa 1/3"));
        Assert.True(File.Exists(Arquivo(nome)));
    }

    [Theory, InlineData(0), InlineData(4)]
    public void RedeAtrasadaNuncaRessuscitaNemAumentaSaldoGravado(int saldo)
    {
        var rel = new Relogios(mono, sistema, rede);
        var e = new EstadoSessao(Inicio, Inicio + Dez, 600, Inicio.AddMinutes(10 - saldo));
        var repo = new RepositorioSessao(Arquivo("sessao.json"));
        repo.Salvar(e);
        rede.Hora = Inicio.AddHours(-3);
        var s = Sessao.Restaurar(repo.Carregar()!, rel);
        Assert.Equal(TimeSpan.FromMinutes(saldo), s.TempoRestante);
        rede.Hora = null;
        s = Sessao.Restaurar(e, rel);
        Avancar(TimeSpan.FromMinutes(1));
        rede.Hora = Inicio.AddHours(-3);
        s.Ressincronizar(rel);
        Assert.Equal(TimeSpan.FromMinutes(Math.Max(0, saldo - 1)), s.TempoRestante);
        Assert.Equal(s.TempoRestante, Sessao.Restaurar(s.GerarEstado(), rel).TempoRestante);
    }

    [Fact]
    public void OfflineInformaPrazoProvisorioAteReconectarSemEstenderSaldo()
    {
        rede.Hora = null;
        sistema.AgoraUtc = Inicio.AddDays(-7);
        var m = Novo();
        Assert.True(m.IniciarSessao(Dez).Status.Provisoria);
        Avancar(TimeSpan.FromMinutes(2));
        m.Tick();
        sistema.AgoraUtc = Inicio.AddDays(30);
        m = Novo();
        Assert.Equal(480, m.Status().RestanteSegundos);
        rede.Hora = Inicio.AddMinutes(2);
        m.Tick();
        Assert.False(m.Status().Provisoria);
        Assert.Equal(Inicio + Dez, m.Status().FimUtc);
    }

    [Fact]
    public void FracaoDeSegundoNaoCriaArquivoQueOProprioMotorRecusa()
    {
        var m = Novo();
        Assert.False(m.IniciarSessao(Dez + TimeSpan.FromMilliseconds(1)).Aceita);
        Assert.False(File.Exists(Arquivo("sessao.json")));
    }

    [Fact]
    public void ListaVaziaNaoPodeSerAceitaSeRepositorioRecusaNaReabertura()
    {
        var m = Novo();
        Assert.False(m.SalvarLista(new()).Aceita);
        Assert.True(m.LerLista().Bloqueia("instagram.com"));
        Assert.True(Novo().LerLista().Bloqueia("instagram.com"));
    }

    [Theory, InlineData("sessao.json"), InlineData("agenda.json"), InlineData("lista.json")]
    public void FalhaAposTrocaConfirmaConteudoDoDestinoAntesDeResponder(string nome)
    {
        var caminho = Arquivo(nome);
        void TrocaComFalha()
        {
            File.Move(caminho + ".tmp", caminho, true);
            throw new IOException("falha depois da troca");
        }
        switch (nome)
        {
            case "sessao.json":
                new RepositorioSessao(caminho, TrocaComFalha).Salvar(new(Inicio, Inicio + Dez, 600, Inicio));
                Assert.Equal(Inicio + Dez, Novo().Status().FimUtc);
                break;
            case "agenda.json":
                new RepositorioAgenda(caminho, TrocaComFalha).Salvar(new(new([Janela]), Inicio, false));
                Assert.True(Novo().Status().SoAgenda);
                break;
            default:
                new RepositorioLista(caminho, TrocaComFalha).Salvar(new ListaBloqueio().ComItem(new(TipoItem.Dominio, "teste.example")));
                Assert.True(Novo().LerLista().Bloqueia("teste.example"));
                break;
        }
    }

    [Fact]
    public void SaltoDeFusoQueEliminaUnicoMinutoLivreProcuraAProximaSemana()
    {
        var fuso = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
        var agenda = new Agenda([new([1,2,3,4,5,6,7], "12:00", "00:00", true),
            new([1,2,3,4,5,6], "00:00", "12:00", true), new([7], "00:00", "02:30", true),
            new([7], "02:31", "12:00", true)]);
        var agora = DateTimeOffset.Parse("2026-03-01T08:00:00Z");
        Assert.Equal(DateTimeOffset.Parse("2026-03-15T06:30:00Z"), agenda.Consultar(agora, fuso).Fim);
    }

    [Fact]
    public void DobraDoFusoTemDuasJanelasEUniaoCalculadaEmTempoAbsoluto()
    {
        var fuso = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
        var agenda = new Agenda([new([7], "01:15", "01:45", true)]);
        var inicio = DateTimeOffset.Parse("2026-11-01T05:15:00Z");
        var primeira = agenda.Consultar(inicio, fuso);
        Assert.Equal(inicio.AddMinutes(30), primeira.Fim);
        Assert.Equal(inicio.AddHours(1), primeira.Proxima);
        Assert.Equal(inicio.AddMinutes(90), agenda.Consultar(inicio, fuso, TimeSpan.FromHours(1)).Fim);
    }

    [Fact]
    public void PrazoDeSessaoCorrompidaNaoEstendeAoReconectarComHoraAnterior()
    {
        var caminho = Arquivo("sessao.json");
        File.WriteAllText(caminho, "{");
        File.SetLastWriteTimeUtc(caminho, Inicio.AddYears(2).UtcDateTime);
        rede.Hora = null;
        var m = Novo();
        m.Tick();
        Avancar(TimeSpan.FromHours(11));
        rede.Hora = Inicio.AddHours(-2);
        m.Tick();
        Assert.InRange(m.Status().RestanteSegundos, 0, 3600);
        Avancar(TimeSpan.FromHours(1));
        m.Tick();
        Assert.False(m.Status().Ativa);
        Assert.False(Novo().Status().Ativa);
    }

    [Fact]
    public void PlacaAusenteDuranteDevolucaoEParadaDoFiltroQueFalhaMantemAviso()
    {
        var placa = new Placa();
        using var servidor = new Servidor();
        var m = Novo(servidor: servidor, placa: placa);
        Assert.True(m.IniciarSessao(Dez).Aceita);
        Avancar(Dez);
        placa.Disponivel = false;
        m.Tick();
        Assert.True(m.Status().DnsIncompleto);
        Assert.True(servidor.EstaAtivo);
        Assert.False(placa.Firewall);
        placa.Disponivel = true;
        servidor.FalharAoParar = true;
        m.Tick();
        Assert.True(placa.Atual.Ipv4Dhcp);
        Assert.True(m.Status().DnsIncompleto);
        Assert.Equal("recuperacao_pendente", m.IniciarSessao(Dez).Motivo);
        servidor.FalharAoParar = false;
        m.Tick();
        Assert.Empty(m.Status().Pendencias);
        Assert.False(servidor.EstaAtivo);
    }

    sealed class Servidor : IServidorDnsLocal
    {
        public bool EstaAtivo { get; private set; }
        public bool FalharAoParar { get; set; }
        public bool FalhaEncaminhamento => false;
        public void GarantirIniciado() => EstaAtivo = true;
        public void AtualizarRegras(RegrasFiltroDns regras) { }
        public void Parar()
        {
            if (FalharAoParar) throw new IOException("parada simulada");
            EstaAtivo = false;
        }
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    sealed class Placa : ISistemaDnsRede
    {
        public ConfiguracaoDnsInterface Atual = new(7, "{A}", "A", true, true, [], false, false, []);
        public bool Disponivel = true;
        public bool Firewall;
        public IReadOnlyList<ConfiguracaoDnsInterface> ObterInterfacesAtivas() => Disponivel ? [Atual] : [];
        public void AplicarDnsLoopback(ConfiguracaoDnsInterface iface) =>
            Atual = iface with { Ipv4Dhcp = false, ServidoresIpv4 = ["127.0.0.1"] };
        public void RestaurarDnsInterface(ConfiguracaoDnsInterface iface) => Atual = iface;
        public void LimparCacheDns() { }
        public bool RegrasFirewallAtivas(string nomeGrupo, string exeServico) => Firewall;
        public void GarantirRegrasFirewall(string nomeGrupo, string exeServico) => Firewall = true;
        public void RemoverRegrasFirewall(string nomeGrupo) => Firewall = false;
        public bool AlgumaRegraFirewallPresente(string nomeGrupo) => Firewall;
    }
}

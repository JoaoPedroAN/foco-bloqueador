using Foco.Nucleo;
using Foco.Nucleo.Testes.Falsos;
using Foco.Servico;

namespace Foco.Nucleo.Testes;

/// <summary>W05: o motor do serviço (sem Windows de verdade): arquivos temporários e relógios falsos. Nada de serviço nem de hosts real.</summary>
public class ServicoMotorTestes : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "foco-w05-" + Guid.NewGuid().ToString("N"));
    private readonly string _hosts;
    private const string HostsOriginal = "127.0.0.1 localhost\r\n# meu\r\n10.0.0.5 nas\r\n";
    private readonly MonotonicoFalso _mono = new(TimeSpan.FromHours(1));
    private readonly SistemaFalso _sistema = new() { AgoraUtc = T0 };
    private readonly RedeFalsa _rede = new() { Hora = T0 };
    private readonly List<string> _log = [];

    public ServicoMotorTestes()
    {
        Directory.CreateDirectory(_pasta);
        _hosts = Path.Combine(_pasta, "hosts");
        File.WriteAllBytes(_hosts, System.Text.Encoding.Latin1.GetBytes(HostsOriginal));
    }
    public void Dispose() { try { Directory.Delete(_pasta, true); } catch { /* limpeza */ } }

    private MotorServico NovoMotor(Limites? limites = null, MonotonicoFalso? mono = null) => new(
        _pasta,
        new AplicadorHosts(_hosts, Path.Combine(_pasta, "hosts.foco-original"), new MontadorHosts(MarcadoresHosts.Producao), () => { }),
        new Relogios(mono ?? _mono, _sistema, _rede),
        limites ?? Limites.Producao,
        () => ListaPadrao.Carregar(dev: false),
        _log.Add);

    [Fact]
    public void R5_SessaoNaoSalvaNaoEntraEmVigor()
    {
        var m = NovoMotor();
        Directory.CreateDirectory(Path.Combine(_pasta, "sessao.json.tmp"));
        Assert.NotNull(Record.Exception(() => m.IniciarSessao(TimeSpan.FromMinutes(30))));
        m.Tick();
        Assert.False(m.Status().Ativa);
        Assert.False(NovoMotor().Status().Ativa);
        Assert.Equal(HostsOriginal, Hosts());
    }

    [Theory, InlineData(true), InlineData(false)]
    public void R5_ListaNaoSalvaNaoEntraEmVigor(bool adicionar)
    {
        var m = NovoMotor();
        var item = new ItemLista(TipoItem.Dominio, "novo.example.org");
        Directory.CreateDirectory(Path.Combine(_pasta, "lista.json.tmp"));
        Assert.NotNull(Record.Exception(() => adicionar ? m.AdicionarALista(item) : m.SalvarLista(m.LerLista().ComItem(item))));
        Assert.DoesNotContain(item, m.LerLista().ItensAtivos());
        Assert.DoesNotContain(item, NovoMotor().LerLista().ItensAtivos());
    }

    [Fact]
    public void R5_GravacaoPeriodicaFalhaMasFimRemoveHosts()
    {
        var m = NovoMotor();
        var hora = T0.ToLocalTime();
        Assert.Null(m.AlterarAgenda([new([1,2,3,4,5,6,7], hora.ToString("HH:mm"), hora.AddMinutes(10).ToString("HH:mm"), true)]));
        Assert.Contains("instagram.com", Hosts());
        Directory.CreateDirectory(Path.Combine(_pasta, "agenda.json.tmp"));
        _rede.Hora = T0.AddMinutes(11);
        _mono.Avancar(TimeSpan.FromMinutes(11));
        m.Tick();
        Assert.Equal(HostsOriginal, Hosts());
        Assert.False(m.Status().Ativa);
        Assert.Contains("agenda", m.Status().Pendencias);
    }

    [Fact]
    public void R5_DuracaoImpossivelEDataFutura()
    {
        var c = Path.Combine(_pasta, "sessao.json");
        new RepositorioSessao(c).Salvar(new(T0, T0.AddHours(1), long.MaxValue, T0));
        File.SetLastWriteTimeUtc(c, T0.AddYears(1).UtcDateTime);
        var st = NovoMotor().Status();
        Assert.True(st.Corrompida);
        Assert.Equal(T0.AddHours(12), st.FimUtc);
    }

    [Theory, InlineData("drive.google.com"), InlineData("a.docs.google.com"), InlineData("googleusercontent.com"), InlineData("nih.gov")]
    public void R5_EssenciaisNaoEntramNemPorListaAntiga(string dominio)
    {
        var item = new ItemLista(TipoItem.Dominio, dominio);
        var antiga = new ListaBloqueio().ComItem(item);
        var m = NovoMotor();
        Assert.False(m.AdicionarALista(item).Aceita);
        Assert.False(m.SalvarLista(antiga).Aceita);
        new RepositorioLista(Path.Combine(_pasta, "lista.json")).Salvar(antiga);
        NovoMotor().IniciarSessao(TimeSpan.FromMinutes(10));
        Assert.DoesNotContain(dominio, Hosts());
    }

    [Fact]
    public void R5_RecusaHostsUtf16()
    {
        File.WriteAllText(_hosts, HostsOriginal, System.Text.Encoding.Unicode);
        var antes = Hosts();
        NovoMotor().IniciarSessao(TimeSpan.FromMinutes(10));
        Assert.Equal(antes, Hosts());
    }

    [Fact]
    public void R5_CompartilhamentoTransitorioDuranteLimpeza()
    {
        var m = NovoMotor();
        m.IniciarSessao(TimeSpan.FromMinutes(10));
        _mono.Avancar(TimeSpan.FromMinutes(11));
        using var trava = File.Open(_hosts, FileMode.Open, FileAccess.Read, FileShare.None);
        var liberar = new Thread(() => { Thread.Sleep(40); trava.Dispose(); });
        liberar.Start();
        m.Tick();
        liberar.Join();
        Assert.Equal(HostsOriginal, Hosts());
    }

    [Fact]
    public void R5_RecuperacaoPendenteImpedeNovaSessao()
    {
        var m = NovoMotor();
        m.IniciarSessao(TimeSpan.FromMinutes(10));
        _mono.Avancar(TimeSpan.FromMinutes(11));
        using (var trava = File.Open(_hosts, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            m.Tick();
            Assert.Contains("hosts", m.Status().Pendencias);
            Assert.False(m.IniciarSessao(TimeSpan.FromMinutes(10)).Aceita);
        }
        m.Tick();
        Assert.Empty(m.Status().Pendencias);
        Assert.True(m.IniciarSessao(TimeSpan.FromMinutes(10)).Aceita);
    }

    [Fact]
    public void R5_DriveNaoAceitaRedirecionamento()
    {
        var m = NovoMotor();
        var r = new ItemLista(TipoItem.Redirecionamento, "drive.google.com=>strict.bing.com");
        var lista = new ListaBloqueio().ComItem(r);
        Assert.False(m.AdicionarALista(r).Aceita);
        Assert.False(m.SalvarLista(lista).Aceita);
        Assert.Equal(Dns.AcaoFiltroDns.RepassarUpstream, new Dns.RegrasFiltroDns(lista, null).Decidir("drive.google.com").Acao);
    }

    [Fact]
    public void R5_CheckpointVencidoNaoEquivaleAFalha()
    {
        var m = NovoMotor();
        var h = T0.ToLocalTime().AddHours(2);
        Assert.Null(m.AlterarAgenda([new([1,2,3,4,5,6,7], h.ToString("HH:mm"), h.AddHours(1).ToString("HH:mm"), true)]));
        _rede.Hora = T0.AddMinutes(2);
        Assert.Empty(m.Status().Pendencias);
        Assert.True(m.IniciarSessao(TimeSpan.FromMinutes(10)).Aceita);
    }

    private string Hosts() => System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(_hosts));

    [Fact]
    public void IniciarSessao_AplicaOHostsNaHora()
    {
        var m = NovoMotor();
        var r = m.IniciarSessao(TimeSpan.FromMinutes(30));
        Assert.True(r.Aceita);
        Assert.True(m.Status().Ativa);
        Assert.Contains("0.0.0.0 instagram.com", Hosts());
        Assert.StartsWith(HostsOriginal, Hosts()); // o que o usuário tinha continua lá
    }

    [Fact]
    public void IniciarSessao_ForaDosLimites_Recusada()
    {
        var m = NovoMotor();
        Assert.Equal("muito_curta", m.IniciarSessao(TimeSpan.FromMinutes(1)).Motivo);
        Assert.Equal("muito_longa", m.IniciarSessao(TimeSpan.FromHours(13)).Motivo);
        Assert.Equal(HostsOriginal, Hosts());
    }

    [Fact]
    public void IniciarSessao_JaExisteUma_Recusada_ENaoMudaOFim()
    {
        var m = NovoMotor();
        m.IniciarSessao(TimeSpan.FromMinutes(30));
        var fim = m.Status().FimUtc;
        var r = m.IniciarSessao(TimeSpan.FromHours(2));
        Assert.False(r.Aceita);
        Assert.Equal("ja_ativa", r.Motivo);
        Assert.Equal(fim, m.Status().FimUtc);
    }

    [Fact]
    public void Servico_SessaoTermina_RemoveBloqueio()
    {
        var m = NovoMotor();
        m.IniciarSessao(TimeSpan.FromMinutes(10));
        m.Tick();
        _mono.Avancar(TimeSpan.FromMinutes(9));
        m.Tick();
        Assert.Contains("instagram.com", Hosts());
        _mono.Avancar(TimeSpan.FromMinutes(1));
        m.Tick();
        Assert.False(m.Status().Ativa);
        Assert.Equal(HostsOriginal, Hosts()); // byte a byte
    }

    [Fact]
    public void Servico_ReiniciadoComSessaoAtiva_ReaplicaBloqueio()
    {
        NovoMotor().IniciarSessao(TimeSpan.FromMinutes(30));
        File.WriteAllBytes(_hosts, System.Text.Encoding.Latin1.GetBytes(HostsOriginal)); // alguém limpou o hosts com o serviço parado
        var novo = NovoMotor(mono: new MonotonicoFalso(TimeSpan.FromMinutes(3))); // "reinício": contador monotônico zerou
        novo.Tick();
        Assert.True(novo.Status().Ativa);
        Assert.Contains("0.0.0.0 instagram.com", Hosts());
    }

    [Fact]
    public void Servico_UsuarioApagaOBlocoDuranteASessao_VoltaNoPrimeiroTick()
    {
        var m = NovoMotor();
        m.IniciarSessao(TimeSpan.FromMinutes(30));
        File.WriteAllBytes(_hosts, System.Text.Encoding.Latin1.GetBytes(HostsOriginal));
        _mono.Avancar(TimeSpan.FromSeconds(5));
        m.Tick();
        Assert.Contains("0.0.0.0 instagram.com", Hosts());
    }

    [Fact]
    public void Servico_AdicaoDuranteSessao_BloqueiaNaHora()
    {
        var m = NovoMotor();
        m.IniciarSessao(TimeSpan.FromMinutes(30));
        Assert.DoesNotContain("exemplo-novo.com", Hosts());
        var r = m.AdicionarALista(ItemLista.Criar(TipoItem.Dominio, "exemplo-novo.com")!);
        Assert.True(r.Aceita);
        m.Tick(); // no máximo um ciclo (5 s) depois
        Assert.Contains("0.0.0.0 exemplo-novo.com", Hosts());
        // e sobrevive a um reinício (a lista foi gravada)
        Assert.Contains(NovoMotor().LerLista().ItensAtivos(), i => i.Valor == "exemplo-novo.com");
    }

    [Fact]
    public void Servico_SalvarListaRemovendoDuranteSessao_Recusado_ForaDelaAceito()
    {
        var m = NovoMotor();
        var menor = m.LerLista().SemDominio("instagram.com");
        Assert.True(m.SalvarLista(menor).Aceita); // sem sessão tudo pode
        Assert.False(NovoMotor().LerLista().Bloqueia("instagram.com"));

        var m2 = NovoMotor();
        m2.SalvarLista(ListaPadrao.Carregar(false));
        m2.IniciarSessao(TimeSpan.FromMinutes(30));
        var r = m2.SalvarLista(m2.LerLista().SemDominio("instagram.com"));
        Assert.False(r.Aceita);
        Assert.True(m2.LerLista().Bloqueia("instagram.com"));
    }

    [Fact]
    public void Servico_SemArquivoDeLista_UsaAListaPadrao()
    {
        Assert.False(File.Exists(Path.Combine(_pasta, "lista.json")));
        Assert.True(NovoMotor().LerLista().Bloqueia("instagram.com"));
    }

    // ---- Pendência: SessaoCorrompidaException sem soltar o bloqueio, no máximo 12 h ----
    [Fact]
    public void Servico_SessaoJsonCorrompido_MantemBloqueioAte12hDepoisDaUltimaGravacao()
    {
        var caminho = Path.Combine(_pasta, "sessao.json");
        File.WriteAllText(caminho, "{ isto nao e json");
        File.SetLastWriteTimeUtc(caminho, T0.UtcDateTime);

        _sistema.AgoraUtc = T0.AddHours(11);
        _rede.Hora = null;
        var m = NovoMotor();
        m.Tick();
        Assert.True(m.Status().Ativa);
        Assert.True(m.Status().Corrompida);
        Assert.Contains("0.0.0.0 instagram.com", Hosts());
        Assert.Contains(_log, l => l.Contains("sessao.json", StringComparison.OrdinalIgnoreCase));

        _sistema.AgoraUtc = T0.AddHours(12).AddMinutes(1);
        m.Tick();
        Assert.False(m.Status().Ativa);
        Assert.Equal(HostsOriginal, Hosts()); // não trava para sempre
        // e uma sessão nova já pode começar (o arquivo ruim é guardado ao lado, não apagado)
        Assert.True(m.IniciarSessao(TimeSpan.FromMinutes(30)).Aceita);
        Assert.True(File.Exists(caminho + ".corrompido"));
    }

    [Fact]
    public void Servico_SessaoJsonCorrompido_NaoPermiteIniciarOutraDentroDoPrazo()
    {
        var caminho = Path.Combine(_pasta, "sessao.json");
        File.WriteAllText(caminho, "{}");
        File.SetLastWriteTimeUtc(caminho, T0.UtcDateTime);
        _sistema.AgoraUtc = T0.AddHours(1);
        _rede.Hora = null;
        var m = NovoMotor();
        Assert.Equal("ja_ativa", m.IniciarSessao(TimeSpan.FromMinutes(30)).Motivo);
    }

    // Regressão (revisão W05 r1): erro de leitura que NÃO é "arquivo corrompido" (antivírus/backup segurando o arquivo) não pode soltar o bloqueio.
    [Fact]
    public void Servico_SessaoJsonTravadoAoReiniciar_NaoSoltaOBloqueio()
    {
        NovoMotor().IniciarSessao(TimeSpan.FromMinutes(30));
        var caminho = Path.Combine(_pasta, "sessao.json");
        var fimOriginal = NovoMotor().Status().FimUtc;
        var conteudoAntes = File.ReadAllText(caminho);

        var novo = NovoMotor(mono: new MonotonicoFalso(TimeSpan.Zero)); // "serviço reiniciou"
        using (new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => novo.Tick());
            Assert.Contains("0.0.0.0 instagram.com", Hosts()); // o bloco que já estava no hosts não sai
            Assert.ThrowsAny<IOException>(() => novo.Tick());   // e o ciclo seguinte também tenta ler de novo, sem dar a sessão por inexistente
            Assert.Contains("0.0.0.0 instagram.com", Hosts());
            // nada de começar sessão nova por cima do arquivo verdadeiro
            Assert.ThrowsAny<IOException>(() => novo.IniciarSessao(TimeSpan.FromMinutes(10)));
        }
        Assert.Equal(conteudoAntes, File.ReadAllText(caminho)); // o arquivo travado continua igual

        novo.Tick(); // destravou: lê, restaura e segue com a sessão ORIGINAL
        Assert.True(novo.Status().Ativa);
        Assert.Equal(fimOriginal, novo.Status().FimUtc);
        Assert.Contains("0.0.0.0 instagram.com", Hosts());
    }

    // ---- Pendência: Ressincronizar com a hora real da rede ----
    [Fact]
    public void Servico_ReiniciaSemRede_FicaProvisoria_EResincronizaQuandoARedeAparece()
    {
        NovoMotor().IniciarSessao(TimeSpan.FromMinutes(60));
        _rede.Hora = null;
        var mono2 = new MonotonicoFalso(TimeSpan.Zero);
        var m = NovoMotor(mono: mono2);
        m.Tick();
        Assert.True(m.Status().Provisoria);
        mono2.Avancar(TimeSpan.FromMinutes(5));
        _rede.Hora = T0.AddMinutes(50); // a rede mostra que já passaram 50 min de verdade
        m.Tick();
        Assert.False(m.Status().Provisoria);
        Assert.InRange(m.Status().RestanteSegundos, 9 * 60, 10 * 60 + 1);
    }

    // ---- Pendência: sessão iniciada sem rede com o relógio errado ----
    [Fact]
    public void Servico_IniciadaSemRedeComRelogioAtrasado_RefazOFimQuandoARedeAparece()
    {
        _rede.Hora = null;
        _sistema.AgoraUtc = T0.AddHours(-2); // relógio do sistema atrasado
        var m = NovoMotor();
        m.IniciarSessao(TimeSpan.FromMinutes(30));
        Assert.Equal(T0.AddHours(-2).AddMinutes(30), m.Status().FimUtc);

        _mono.Avancar(TimeSpan.FromMinutes(10));
        _rede.Hora = T0.AddMinutes(10); // hora real
        m.Tick();
        Assert.Equal(T0.AddMinutes(10).AddMinutes(20), m.Status().FimUtc); // hora da rede + o que falta
        Assert.True(m.Status().Ativa);

        // e o arquivo gravado já tem o fim certo: um reinício com rede não encerra nem alonga
        var m2 = NovoMotor(mono: new MonotonicoFalso(TimeSpan.Zero));
        m2.Tick();
        Assert.True(m2.Status().Ativa);
        Assert.InRange(m2.Status().RestanteSegundos, 19 * 60, 20 * 60 + 6);
    }

    [Fact]
    public void Servico_IniciadaSemRede_ReiniciaComRedeEDelayedClock_NaoEncerraCedo()
    {
        _rede.Hora = null;
        _sistema.AgoraUtc = T0.AddHours(-2);
        NovoMotor().IniciarSessao(TimeSpan.FromMinutes(30)); // FimUtc "errado" (2 h no passado em relação à rede)
        _rede.Hora = T0; // reinício, e agora há rede
        var m = NovoMotor(mono: new MonotonicoFalso(TimeSpan.Zero));
        m.Tick();
        Assert.True(m.Status().Ativa); // sem a correção a sessão acabaria na hora, pois FimUtc < hora da rede
        Assert.InRange(m.Status().RestanteSegundos, 29 * 60, 30 * 60 + 1);
        Assert.InRange((m.Status().FimUtc!.Value - T0.AddMinutes(30)).TotalSeconds, -6, 6);
    }
}

public class SessaoIniciadaSemRedeTestes
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Sessao_IniciadaSemRede_ReancorarFim_UsaHoraDaRedeMaisRestante()
    {
        var mono = new MonotonicoFalso(TimeSpan.Zero);
        var rede = new RedeFalsa { Hora = null };
        var rel = new Relogios(mono, new SistemaFalso { AgoraUtc = T0.AddHours(-3) }, rede);
        var s = Sessao.Iniciar(TimeSpan.FromMinutes(40), rel, Limites.Producao).Sessao!;
        Assert.True(s.IniciadaSemRede);
        Assert.False(s.ReancorarFim(rel)); // sem rede: nada muda
        mono.Avancar(TimeSpan.FromMinutes(15));
        rede.Hora = T0;
        Assert.True(s.ReancorarFim(rel));
        Assert.Equal(T0.AddMinutes(25), s.FimUtc);
        Assert.Equal(T0.AddMinutes(-15), s.InicioUtc);
        Assert.False(s.IniciadaSemRede);
        Assert.Equal(TimeSpan.FromMinutes(25), s.TempoRestante);
    }

    [Fact]
    public void Sessao_IniciadaComRede_NaoEhMarcadaESemMudanca()
    {
        var rel = new Relogios(new MonotonicoFalso(TimeSpan.Zero), new SistemaFalso { AgoraUtc = T0 }, new RedeFalsa { Hora = T0 });
        var s = Sessao.Iniciar(TimeSpan.FromMinutes(40), rel, Limites.Producao).Sessao!;
        Assert.False(s.IniciadaSemRede);
        Assert.False(s.ReancorarFim(rel));
    }

    [Fact]
    public void EstadoSessao_GravaEReaprendeAMarcaSemRede_EArquivoAntigoSemACampoContinuaLegivel()
    {
        var rel = new Relogios(new MonotonicoFalso(TimeSpan.Zero), new SistemaFalso { AgoraUtc = T0 }, new RedeFalsa { Hora = null });
        var estado = Sessao.Iniciar(TimeSpan.FromMinutes(40), rel, Limites.Producao).Sessao!.GerarEstado();
        Assert.True(estado.IniciadaSemRede);
        var pasta = Path.Combine(Path.GetTempPath(), "foco-w05r-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repo = new RepositorioSessao(Path.Combine(pasta, "sessao.json"));
            repo.Salvar(estado);
            Assert.True(repo.Carregar()!.IniciadaSemRede);
            File.WriteAllText(Path.Combine(pasta, "sessao.json"),
                "{\"InicioUtc\":\"2026-12-20T10:00:00+00:00\",\"FimUtc\":\"2026-12-20T10:30:00+00:00\",\"DuracaoSegundos\":1800,\"UltimoHorarioUtc\":\"2026-12-20T10:00:00+00:00\"}");
            Assert.False(repo.Carregar()!.IniciadaSemRede);
        }
        finally { try { Directory.Delete(pasta, true); } catch { } }
    }
}

public class RepositorioListaTestes : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "foco-w05l-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_pasta, true); } catch { } }

    [Fact]
    public void SalvarECarregar_FuncionaESemArquivoDevolveNull()
    {
        var repo = new RepositorioLista(Path.Combine(_pasta, "lista.json"));
        Assert.Null(repo.Carregar());
        var lista = ListaPadrao.Carregar(false);
        repo.Salvar(lista);
        Assert.Equal(lista.ItensAtivos().Count, repo.Carregar()!.ItensAtivos().Count);
    }

    [Fact]
    public void QuedaNoMeioDaGravacao_MantemAListaAnteriorIntegra()
    {
        var caminho = Path.Combine(_pasta, "lista.json");
        var original = ListaPadrao.Carregar(false);
        new RepositorioLista(caminho).Salvar(original);
        var queda = new RepositorioLista(caminho, aoMeioDaGravacao: () => throw new IOException("queda simulada"));
        Assert.Throws<IOException>(() => queda.Salvar(original.SemDominio("instagram.com")));
        Assert.True(new RepositorioLista(caminho).Carregar()!.Bloqueia("instagram.com"));
    }

    [Fact]
    public void ArquivoIlegivel_LancaListaCorrompidaException()
    {
        var caminho = Path.Combine(_pasta, "lista.json");
        Directory.CreateDirectory(_pasta);
        File.WriteAllText(caminho, "isto nao e json");
        Assert.Throws<ListaCorrompidaException>(() => new RepositorioLista(caminho).Carregar());
    }

    [Fact]
    public void Motor_ListaCorrompida_GuardaOArquivoRuimEUsaAPadrao()
    {
        Directory.CreateDirectory(_pasta);
        File.WriteAllText(Path.Combine(_pasta, "lista.json"), "{{{");
        var hosts = Path.Combine(_pasta, "hosts");
        File.WriteAllText(hosts, "");
        var log = new List<string>();
        var m = new MotorServico(_pasta,
            new AplicadorHosts(hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { }),
            new Relogios(new MonotonicoFalso(TimeSpan.Zero), new SistemaFalso { AgoraUtc = DateTimeOffset.UtcNow }, new RedeFalsa()),
            Limites.Producao, () => ListaPadrao.Carregar(false), log.Add);
        Assert.True(m.LerLista().Bloqueia("instagram.com"));
        Assert.True(File.Exists(Path.Combine(_pasta, "lista.json.corrompida")));
        Assert.Contains(log, l => l.Contains("lista.json"));
    }
}

public class RelogioRedeHttpTestes
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SemAtualizar_DevolveNull_ComDuasFontes_UsaAMediana()
    {
        var mono = new MonotonicoFalso(TimeSpan.Zero);
        var r = new RelogioRedeHttp([() => T0, () => T0.AddSeconds(2), () => T0.AddSeconds(1)], mono);
        Assert.Null(r.ObterHoraUtc());
        r.Atualizar();
        Assert.Equal(T0.AddSeconds(1), r.ObterHoraUtc());
        mono.Avancar(TimeSpan.FromSeconds(30)); // a hora anda junto com o contador monotônico
        Assert.Equal(T0.AddSeconds(31), r.ObterHoraUtc());
    }

    [Fact]
    public void UmaFonteSo_NaoBasta_FontesQueFalhamSaoIgnoradas()
    {
        var mono = new MonotonicoFalso(TimeSpan.Zero);
        var r = new RelogioRedeHttp([() => T0, () => null, () => throw new HttpRequestException("sem rede")], mono);
        r.Atualizar();
        Assert.Null(r.ObterHoraUtc());
        var r2 = new RelogioRedeHttp([() => T0, () => T0.AddSeconds(1), () => null], mono);
        r2.Atualizar();
        Assert.NotNull(r2.ObterHoraUtc());
    }

    [Fact]
    public void FontesQueDiscordamMuito_Descartam()
    {
        var r = new RelogioRedeHttp([() => T0, () => T0.AddHours(3), () => T0.AddHours(6)], new MonotonicoFalso(TimeSpan.Zero));
        r.Atualizar();
        Assert.Null(r.ObterHoraUtc());
    }
}

public class LimitadorDeTentativasTestes
{
    // Regressão (W05, achado no runner): o primeiro Atualizar do serviço estourava (TimeSpan.MinValue) e derrubava "iniciar-sessao".
    [Fact]
    public void PrimeiraChamadaSempreRoda_EmSeguidaNao_DepoisDoIntervaloSim()
    {
        var mono = new MonotonicoFalso(TimeSpan.FromSeconds(5));
        var l = new LimitadorDeTentativas(mono, TimeSpan.FromSeconds(30));
        var n = 0;
        l.Tentar(() => n++);
        Assert.Equal(1, n);
        mono.Avancar(TimeSpan.FromSeconds(29));
        l.Tentar(() => n++);
        Assert.Equal(1, n);
        mono.Avancar(TimeSpan.FromSeconds(2));
        l.Tentar(() => n++);
        Assert.Equal(2, n);
    }

    [Fact]
    public void Motor_IniciarSessao_ChamaAAtualizacaoDaRedeSemEstourar()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "foco-w05x-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            var hosts = Path.Combine(pasta, "hosts"); File.WriteAllText(hosts, "");
            var mono = new MonotonicoFalso(TimeSpan.Zero);
            var lim = new LimitadorDeTentativas(mono, TimeSpan.FromSeconds(30));
            var chamadas = 0;
            var m = new MotorServico(pasta, new AplicadorHosts(hosts, Path.Combine(pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { }),
                new Relogios(mono, new SistemaFalso { AgoraUtc = DateTimeOffset.UtcNow }, new RedeFalsa()), Limites.Producao,
                () => ListaPadrao.Carregar(false), _ => { }, () => lim.Tentar(() => chamadas++));
            Assert.True(m.IniciarSessao(TimeSpan.FromMinutes(30)).Aceita);
            Assert.Equal(1, chamadas);
        }
        finally { try { Directory.Delete(pasta, true); } catch { } }
    }
}

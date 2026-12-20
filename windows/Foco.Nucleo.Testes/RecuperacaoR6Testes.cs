using Foco.Nucleo.Dns;
using Foco.Nucleo.Testes.Falsos;
using Foco.Servico;
using Foco.Servico.Dns;

namespace Foco.Nucleo.Testes;

public class RecuperacaoR6Testes : IDisposable
{
    readonly string pasta = Directory.CreateTempSubdirectory("foco-r6-").FullName;
    readonly AplicadorHosts hosts;
    readonly AplicadorDnsRede dns;
    readonly ConfigServico cfg;
    readonly DateTimeOffset inicio = DateTimeOffset.Parse("2026-12-21T10:00:00Z");
    readonly RepositorioSessao sessao;
    readonly RepositorioAgenda agenda;
    readonly string arquivo;
    const string Original = "# antes\r\n";

    public RecuperacaoR6Testes()
    {
        cfg = ConfigServico.Producao with { PastaDados = pasta };
        sessao = new(cfg.ArquivoSessao);
        agenda = new(Path.Combine(pasta, "agenda.json"));
        arquivo = Path.Combine(pasta, "hosts");
        File.WriteAllText(arquivo, Original);
        hosts = new(arquivo, Path.Combine(pasta, "backup"), new MontadorHosts(MarcadoresHosts.Producao), () => { });
        hosts.Aplicar(["example.org"]);
        dns = new(Path.Combine(pasta, "dns-manifesto.json"), cfg, "simulado.exe", new SemRede(),
            caminhoCoordenacao: Path.Combine(pasta, "coord", "dns-coordenacao.json"));
    }

    public void Dispose() => Directory.Delete(pasta, true);
    sealed class SemRede : ISistemaDnsRede
    {
        public IReadOnlyList<ConfiguracaoDnsInterface> ObterInterfacesAtivas() => [];
        public bool AlgumaRegraFirewallPresente(string grupo) => false;
        public bool RegrasFirewallAtivas(string grupo, string? exe) => false;
        public void AplicarDnsLoopback(ConfiguracaoDnsInterface placa) => throw new InvalidOperationException();
        public void RestaurarDnsInterface(ConfiguracaoDnsInterface placa) => throw new InvalidOperationException();
        public void LimparCacheDns() => throw new InvalidOperationException();
        public void GarantirRegrasFirewall(string grupo, string? exe) => throw new InvalidOperationException();
        public void RemoverRegrasFirewall(string grupo) => throw new InvalidOperationException();
    }

    [Fact]
    public void RecusaDuranteArranqueMesmoSeConsultaDoServicoAindaDizParado()
    {
        sessao.Salvar(new(inicio, inicio.AddMinutes(5), 300, inicio.AddMinutes(5)));
        using var ocupado = File.Open(Path.Combine(pasta, "servico.lock"), FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal(2, RecuperacaoOffline.ConferirOuReparar(pasta, true, () => true, hosts, dns));
        Assert.True(hosts.EstaAplicado());
    }

    [Fact]
    public void SemRegistroDePrazoNaoApagaBlocoDeOrigemIncerta()
    {
        Assert.Equal(2, RecuperacaoOffline.ConferirOuReparar(pasta, true, () => true, hosts, dns));
        Assert.True(hosts.EstaAplicado());
    }

    [Fact]
    public void FimGravadoMesmoComTemporarioOrfaoLiberaEPreservaPendencia()
    {
        sessao.Salvar(new(inicio, inicio.AddMinutes(5), 300, inicio.AddMinutes(5)));
        File.WriteAllText(cfg.ArquivoSessao + ".tmp", "{");
        Assert.Equal(1, RecuperacaoOffline.ConferirOuReparar(pasta, true, () => true, hosts, dns));
        Assert.Equal(Original, File.ReadAllText(arquivo));
        Assert.True(File.Exists(cfg.ArquivoSessao + ".tmp"));
    }

    [Fact]
    public void EdicaoDeTerceiroDepoisDoBlocoSemQuebraNaoSeJuntaALinhaAnterior()
    {
        File.WriteAllText(arquivo, "127.0.0.1 estudo.local");
        hosts.Aplicar(["example.org"]);
        File.AppendAllText(arquivo, "192.0.2.9 aula.local\r\n");
        hosts.Remover();
        Assert.Equal("127.0.0.1 estudo.local\r\n192.0.2.9 aula.local\r\n", File.ReadAllText(arquivo));
    }

    [Fact]
    public void MesmoBootLimpaSemRelogioCivilAposUltimoSegundoERepeteSemReescrever()
    {
        var boot = Guid.NewGuid();
        var inicial = new MarcaDeTempo(boot, 1000);
        sessao.Salvar(new(inicio, inicio.AddMinutes(5), 300, inicio.AddMinutes(4), true) { Marca = inicial });
        int Operar(MarcaDeTempo marca, bool reparar = true) =>
            RecuperacaoOffline.ConferirOuReparar(pasta, reparar, () => true, hosts, dns, marca);
        Assert.Equal(2, Operar(new(Guid.NewGuid(), 99999999)));
        Assert.Equal(2, Operar(new(boot, 999)));
        Assert.Equal(2, Operar(new(boot, 60999)));
        Assert.True(hosts.EstaAplicado());
        Assert.Equal(1, Operar(new(boot, 61000), false));
        Assert.True(hosts.EstaAplicado());
        Assert.Equal(0, Operar(new(boot, 61000)));
        Assert.False(hosts.EstaAplicado());
        Assert.Equal(sessao.Carregar()!.FimUtc, sessao.Carregar()!.UltimoHorarioUtc);
        var data = File.GetLastWriteTimeUtc(cfg.ArquivoSessao);
        Assert.Equal(0, Operar(new(boot, 62000)));
        Assert.Equal(data, File.GetLastWriteTimeUtc(cfg.ArquivoSessao));
    }

    [Fact]
    public void FalhaPersistenteAoZerarSaldoNaoImpedeRetornoDoHosts()
    {
        var boot = Guid.NewGuid();
        sessao.Salvar(new(inicio, inicio.AddMinutes(5), 300, inicio) { Marca = new(boot, 1000) });
        using var travado = File.Open(cfg.ArquivoSessao, FileMode.Open, FileAccess.Read, FileShare.Read);
        Assert.Equal(1, RecuperacaoOffline.ConferirOuReparar(pasta, true, () => true, hosts, dns, new(boot, 301000)));
        Assert.Equal(Original, File.ReadAllText(arquivo));
        Assert.Equal(inicio, sessao.Carregar()!.UltimoHorarioUtc);
    }

    [Fact]
    public void AgendaSobrepostaExigeFimDaUltimaJanela()
    {
        var boot = Guid.NewGuid();
        var hora = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeZoneInfo.Local.GetUtcOffset(inicio));
        sessao.Salvar(new(hora, hora.AddMinutes(5), 300, hora) { Marca = new(boot, 1000) });
        agenda.Salvar(new(new([new([1], "10:04", "10:10", true)]), hora, false) { Marca = new(boot, 1000) });
        Assert.Equal(2, RecuperacaoOffline.ConferirOuReparar(pasta, true, () => true, hosts, dns, new(boot, 301000)));
        Assert.True(hosts.EstaAplicado());
        Assert.Equal(0, RecuperacaoOffline.ConferirOuReparar(pasta, true, () => true, hosts, dns, new(boot, 601000)));
        Assert.Equal(Original, File.ReadAllText(arquivo));
    }

    [Fact]
    public void ParadaPrecisaContinuarConfirmada()
    {
        sessao.Salvar(new(inicio, inicio.AddMinutes(5), 300, inicio.AddMinutes(5)));
        var verificacoes = 0;
        Assert.Equal(2, RecuperacaoOffline.ConferirOuReparar(pasta, true, () => ++verificacoes == 1, hosts, dns));
        Assert.True(hosts.EstaAplicado());
    }

    [Fact]
    public async Task FimLocalNaoSignificaLimpezaConfirmada()
    {
        var relogio = new MonotonicoFalso(TimeSpan.Zero);
        var cliente = new ClienteFalso { Status = new(true, 2, inicio, true, false) };
        var tela = new StatusViewModel(cliente, relogio);
        await tela.AtualizarAsync();
        relogio.Avancar(TimeSpan.FromSeconds(2));
        tela.Passo();
        Assert.False(tela.PodeIniciar);
        Assert.Contains("confirma", tela.Aviso, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("!", TextoBandeja.De(tela).Texto);
        cliente.Status = new(false, 0, null, false, false);
        await tela.AtualizarAsync();
        Assert.True(tela.PodeIniciar);
        Assert.Empty(tela.Aviso);
    }
}

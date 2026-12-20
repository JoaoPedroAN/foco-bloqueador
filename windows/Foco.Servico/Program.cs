using Foco.Nucleo;
using Foco.Nucleo.Dns;
using Foco.Servico;
using Foco.Servico.Dns;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;

if (args.Length == 3 && args[0] is "--fechar-editor-seguro" or "--fechar-janela-suave")
    return SistemaProcessosWindows.ExecutarAuxiliarJanela(args);
if (args.Length == 1 && args[0] == "--vigia")
    return VigiaServico.Executar(ConfigServico.Atual).CodigoSaida;

var cfg = ConfigServico.Atual;
if (args is ["--assistente"]) return AssistenteRecuperacao.Abrir(cfg);
if (args.Length == 1 && args[0] is "--recuperar-rede" or "--conferir" or "--recuperar")
    return RecuperacaoOffline.Executar(cfg, args[0]);

// Rodar na mão (console) mexeria no hosts de verdade: só o Windows como serviço ou o GitHub Actions podem.
if (!WindowsServiceHelpers.IsWindowsService() && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
{
    Console.Error.WriteLine("Foco.Servico é um serviço do Windows: não rode na mão. Ele só é instalado pelo instalador (ou no GitHub Actions).");
    return 2;
}

using var travaServico = !cfg.EhDev && Directory.Exists(cfg.PastaDados)
    ? RecuperacaoOffline.Travar(cfg.PastaDados) : null;
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = cfg.NomeServico);
builder.Services.AddSingleton(new LogArquivo(cfg.ArquivoLog));
builder.Services.AddSingleton(sp =>
{
    var log = sp.GetRequiredService<LogArquivo>();
    var mono = new RelogioMonotonicoReal();
    var rede = RelogioRedeHttp.Padrao(mono);
    var limitador = new LimitadorDeTentativas(mono, TimeSpan.FromSeconds(30)); // no máximo uma consulta de hora a cada 30 s
    void Atualizar() => limitador.Tentar(rede.Atualizar);
    var hosts = new AplicadorHosts(AplicadorHosts.CaminhoHostsDoWindows, Path.Combine(cfg.PastaDados, "hosts.foco-original"),
        new MontadorHosts(cfg.EhDev ? MarcadoresHosts.Dev : MarcadoresHosts.Producao), AplicadorHosts.LimparCacheDns, permitirSistemaReal: true);
    var politicas = new AplicadorPoliticas(Path.Combine(cfg.PastaDados, "politicas-manifesto.json"),
        new RegistroWindowsPoliticas(permitirSistemaReal: true), AplicadorPoliticas.LocalizarDiretoriosFirefoxInstalados,
        log.Escrever, permitirSistemaReal: true);
    var monitor = new MonitorProcessos(new SistemaProcessosWindows());
    var exeServico = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Foco.Servico.exe");
    var endurecimento = new AplicadorEndurecimento(
        Path.Combine(cfg.PastaDados, "endurecimento-manifesto.json"),
        cfg,
        exeServico,
        new SistemaEndurecimentoWindows(),
        log.Escrever);
    var atualizadorListas = new AtualizadorListasExternas(cfg.PastaListasExternas, log: log.Escrever);
    var servidorDns = new ServidorDnsLocal(
        53,
        new RegrasFiltroDns(ListaPadrao.Atual, atualizadorListas.CarregarConjuntoAtual(), ListaPadrao.Atual),
        new UpstreamDnsCloudflare(),
        new CacheDns(mono),
        log.Escrever,
        vincularIpv6: true);
    var dnsRede = new AplicadorDnsRede(
        Path.Combine(cfg.PastaDados, "dns-manifesto.json"),
        cfg,
        exeServico,
        new SistemaDnsRedeWindows(),
        log.Escrever);
    Func<bool>? podeUsarDnsLocal = cfg.EhDev
        ? () => !new AcoesVigiaWindows().ExisteServico(ConfigServico.Producao.NomeServico)
        : null;
    return new MotorServico(cfg.PastaDados, hosts, new Relogios(mono, new RelogioSistemaReal(), rede),
        Limites.Atual, () => ListaPadrao.Atual, log.Escrever, Atualizar, monitor, politicas, endurecimento,
        servidorDns, dnsRede, atualizadorListas, podeUsarDnsLocal);
});
builder.Services.AddSingleton(sp => new ProcessadorComandos(sp.GetRequiredService<MotorServico>(), sp.GetRequiredService<LogArquivo>().Escrever));
System.Security.Principal.SecurityIdentifier? dono = null;
if (!cfg.EhDev)
{
    try
    {
        var marcador = File.ReadAllText(Path.Combine(cfg.PastaDados, "dono.txt")).Split(':');
        if (marcador.Length != 2 || marcador[1].Length != 64 || !marcador[1].All(Uri.IsHexDigit))
            throw new InvalidDataException("Identificação da instalação pessoal inválida.");
        dono = new(marcador[0]);
    }
    catch (FileNotFoundException) { /* candidato de laboratório sem marcador */ }
}
builder.Services.AddSingleton(sp => new ServidorPipe(cfg.NomePipe, sp.GetRequiredService<ProcessadorComandos>(), sp.GetRequiredService<LogArquivo>().Escrever, dono));
builder.Services.AddHostedService<Trabalhador>();
await builder.Build().RunAsync();
return 0;

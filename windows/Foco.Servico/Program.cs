using Foco.Nucleo;
using Foco.Servico;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;

var cfg = ConfigServico.Atual;

// Rodar na mão (console) mexeria no hosts de verdade: só o Windows como serviço ou o GitHub Actions podem.
if (!WindowsServiceHelpers.IsWindowsService() && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
{
    Console.Error.WriteLine("Foco.Servico é um serviço do Windows: não rode na mão. Ele só é instalado pelo instalador (ou no GitHub Actions).");
    return 2;
}

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = cfg.NomeServico);
builder.Services.AddSingleton(new LogArquivo(cfg.ArquivoLog));
builder.Services.AddSingleton(sp =>
{
    var log = sp.GetRequiredService<LogArquivo>();
    var mono = new RelogioMonotonicoReal();
    var rede = RelogioRedeHttp.Padrao(mono);
    var ultima = TimeSpan.MinValue;
    void Atualizar()
    {
        if (mono.Agora - ultima < TimeSpan.FromSeconds(30)) return; // no máximo uma consulta a cada 30 s
        ultima = mono.Agora;
        rede.Atualizar();
    }
    var hosts = new AplicadorHosts(AplicadorHosts.CaminhoHostsDoWindows, Path.Combine(cfg.PastaDados, "hosts.foco-original"),
        new MontadorHosts(cfg.EhDev ? MarcadoresHosts.Dev : MarcadoresHosts.Producao), AplicadorHosts.LimparCacheDns, permitirSistemaReal: true);
    return new MotorServico(cfg.PastaDados, hosts, new Relogios(mono, new RelogioSistemaReal(), rede),
        Limites.Atual, () => ListaPadrao.Atual, log.Escrever, Atualizar);
});
builder.Services.AddSingleton(sp => new ProcessadorComandos(sp.GetRequiredService<MotorServico>(), sp.GetRequiredService<LogArquivo>().Escrever));
builder.Services.AddSingleton(sp => new ServidorPipe(cfg.NomePipe, sp.GetRequiredService<ProcessadorComandos>(), sp.GetRequiredService<LogArquivo>().Escrever));
builder.Services.AddHostedService<Trabalhador>();
await builder.Build().RunAsync();
return 0;

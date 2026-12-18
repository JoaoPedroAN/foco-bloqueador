using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using Foco.Nucleo;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

/// <summary>
/// W06 no runner: o app de verdade (build DEV) conectado ao serviço de verdade. Os prints da janela vêm daqui
/// (captura da tela do runner); no notebook nada disto roda ([FatoSistema]).
/// </summary>
[Collection("Sistema")]
public class InterfaceSistemaTestes : IClassFixture<ServicoFixture>
{
    private readonly ServicoFixture _s;
    public InterfaceSistemaTestes(ServicoFixture s) => _s = s;

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);

    private static string Capturar(string nome)
    {
        if (PastaEvidencias is null) return "";
        Directory.CreateDirectory(PastaEvidencias);
        var script = Path.Combine(RaizDoRepositorio(), "ferramentas", "capturar-tela.ps1");
        return Executar("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Saida \"{Path.Combine(PastaEvidencias, nome)}\"").Saida;
    }

    private static AutomationElement? Janela(int pid, int segundos = 30)
    {
        AutomationElement? j = null;
        EsperarAte(() => (j = AutomationElement.RootElement.FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, pid))) is not null, TimeSpan.FromSeconds(segundos));
        if (j is not null) { try { SetForegroundWindow(new IntPtr(j.Current.NativeWindowHandle)); } catch { } }
        return j;
    }

    private static AutomationElement? Achar(AutomationElement raiz, string id, int segundos = 15)
    {
        AutomationElement? e = null;
        EsperarAte(() => (e = raiz.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id))) is not null && !e.Current.IsOffscreen, TimeSpan.FromSeconds(segundos));
        return e;
    }

    private static void Clicar(AutomationElement e) => ((InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    private static string Texto(AutomationElement e) => e.Current.Name;

    private static List<string> TodosOsBotoesVisiveis(AutomationElement raiz) =>
        raiz.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)).Cast<AutomationElement>()
            .Where(b => !b.Current.IsOffscreen).Select(b => b.Current.Name).ToList();

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Interface_IniciaSessaoPelaJanela_BloqueiaMostraContagemEAvisaSeOServicoCai()
    {
        var exe = Environment.GetEnvironmentVariable("FOCO_APP_EXE");
        Assert.False(string.IsNullOrEmpty(exe), "FOCO_APP_EXE não definido (o workflow publica o app DEV)");
        await _s.UsarListaDeProducao();
        Assert.True(EsperarAte(() => !EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(15)));

        using var app = Process.Start(new ProcessStartInfo(exe!) { UseShellExecute = false })!;
        try
        {
            var janela = Janela(app.Id);
            Assert.NotNull(janela);
            var campo = Achar(janela!, "CampoMinutos");
            Assert.NotNull(campo);
            // 1. tela de escolha, sem botão de parar
            Assert.DoesNotContain(TodosOsBotoesVisiveis(janela!), b => System.Text.RegularExpressions.Regex.IsMatch(b, "parar|cancelar sess|encerrar", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
            Capturar("app-1-escolha.png");

            // 2. o build DEV só aceita 1 a 5 min: campo livre com 1 min, depois "Iniciar sessão" pede a confirmação
            ((ValuePattern)campo!.GetCurrentPattern(ValuePattern.Pattern)).SetValue("1");
            Clicar(Achar(janela!, "BotaoIniciar")!);
            var aviso = Achar(janela!, "TextoConfirmacao");
            Assert.NotNull(aviso);
            Assert.Contains("Não será possível parar até", Texto(aviso!));
            Assert.False(EstaBloqueado("instagram.com"), "antes de confirmar nada pode ser bloqueado");
            Capturar("app-2-confirmacao.png");

            // 3. confirmar: o serviço bloqueia e a janela mostra a contagem regressiva
            Clicar(Achar(janela!, "BotaoConfirmar")!);
            var contagem = Achar(janela!, "TextoContagem");
            Assert.NotNull(contagem);
            Assert.True(EsperarAte(() => EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(10)));
            Assert.Matches(@"^\d\d:\d\d:\d\d$", Texto(contagem!));
            Assert.NotNull(Achar(janela!, "TextoBloqueioAte"));
            Assert.DoesNotContain(TodosOsBotoesVisiveis(janela!), b => System.Text.RegularExpressions.Regex.IsMatch(b, "parar|cancelar|encerrar|iniciar sess", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
            Thread.Sleep(2500);
            Capturar("app-3-sessao-ativa.png");
            Registrar("app-3b-dns-bloqueado.png", "Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,IPAddress; Get-Process Foco.App | Format-Table Name,Id,MainWindowTitle");

            // 4. serviço parado: a janela avisa com clareza (usa SYSTEM e pausa o vigia porque W08 bloqueia sc stop e religa o serviço)
            PararServicoSemVigiaComoSystem(ServicoFixture.Nome, ConfigServico.Dev.NomeTarefaVigia);
            Assert.True(EsperarAte(() => _s.Estado() == "STOPPED", TimeSpan.FromSeconds(20)));
            var msg = Achar(janela!, "TextoServicoIndisponivel", 15);
            Assert.NotNull(msg);
            Assert.Contains("serviço do Foco", Texto(msg!));
            Capturar("app-4-servico-parado.png");

            // 5. impostor: outro programa cria um cano com o mesmo nome; o app não pode confiar nele
            using var cts = new CancellationTokenSource();
            var impostor = Task.Run(async () =>
            {
                while (!cts.IsCancellationRequested)
                {
                    await using var cano = new NamedPipeServerStream(ConfigServico.Dev.NomePipe, PipeDirection.InOut, 4, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    try
                    {
                        await cano.WaitForConnectionAsync(cts.Token);
                        var resp = Encoding.UTF8.GetBytes("{\"ok\":true,\"status\":{\"ativa\":false,\"restanteSegundos\":0,\"provisoria\":false,\"corrompida\":false}}\n");
                        await cano.WriteAsync(resp, cts.Token); await cano.FlushAsync(cts.Token);
                    }
                    catch (Exception) { }
                }
            });
            var avisoImpostor = EsperarAte(() => { var m = Achar(janela!, "TextoServicoIndisponivel", 2); return m is not null && Texto(m).Contains("não é o serviço do Foco"); }, TimeSpan.FromSeconds(15));
            Capturar("app-5-impostor-recusado.png");
            cts.Cancel();
            Assert.True(avisoImpostor, "o app tem de recusar um servidor de pipe que não é o serviço");

            // 6. serviço volta: a janela volta a mostrar a sessão (ela continua gravada)
            Assert.Equal(0, Executar("sc.exe", $"start {ServicoFixture.Nome}").Codigo);
            Assert.True(EsperarAte(() => Achar(janela!, "TextoContagem", 1) is not null || Achar(janela!, "BotaoIniciar", 1) is not null, TimeSpan.FromSeconds(30)));
            Capturar("app-6-servico-voltou.png");
        }
        finally
        {
            try { if (!app.HasExited) app.Kill(true); } catch { }
            Executar("sc.exe", $"start {ServicoFixture.Nome}");
        }
    }
}

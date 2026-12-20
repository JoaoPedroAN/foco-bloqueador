using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Foco.Nucleo;

namespace Foco.App;

public partial class App : Application
{
    private InstanciaUnica? _instanciaUnica;
    private Bandeja? _bandeja;
    private JanelaPrincipal? _janela;
    private JanelaAviso? _aviso;
    private PrincipalViewModel? _vm;
    private bool _consultando;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Nenhuma falha de desenho/timer derruba a janela: registra no log e segue (o bloqueio é do serviço, não do app).
        DispatcherUnhandledException += (_, args) => { RegistrarErro("interface", args.Exception); args.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => RegistrarErro("global", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) => { RegistrarErro("tarefa", args.Exception); args.SetObserved(); };
        var cfg = ConfigServico.Atual;
        _instanciaUnica = new InstanciaUnica(cfg.NomePipe, () => Dispatcher.BeginInvoke(AbrirJanela));
        if (!_instanciaUnica.EhPrimeira) { _instanciaUnica.Dispose(); Shutdown(); return; }

        _vm = new PrincipalViewModel(ClienteServico.Para(cfg), new RelogioMonotonicoReal(), Limites.Atual, () => DateTimeOffset.UtcNow);
        _janela = new JanelaPrincipal(_vm);
        _aviso = new JanelaAviso(_vm.Aviso);
        _vm.Aviso.AoNotificar += _ => Dispatcher.Invoke(() => _aviso?.Exibir());
        _bandeja = new Bandeja();
        _bandeja.AoAbrir += AbrirJanela;
        _bandeja.AoSair += Sair;
        _janela.Show();

        _ = Consultar();
        var umSegundo = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        umSegundo.Tick += (_, _) => { _vm.Status.Passo(); _bandeja.Atualizar(_vm.Status); };
        umSegundo.Start();
        var consulta = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        consulta.Tick += async (_, _) => await Consultar();
        consulta.Start();
    }

    /// <summary>Anota o erro em %LocalAppData%\Foco[Dev]\app.log (sem dados pessoais) e continua.</summary>
    public static void RegistrarErro(string origem, Exception? e, string? pastaDoLog = null)
    {
        try
        {
            var pasta = pastaDoLog ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ConfigServico.Atual.EhDev ? "FocoDev" : "Foco");
            Directory.CreateDirectory(pasta);
            var arq = Path.Combine(pasta, "app.log");
            if (File.Exists(arq) && new FileInfo(arq).Length > 1_000_000) File.Move(arq, arq + ".antigo", true);
            File.AppendAllText(arq, $"{DateTimeOffset.Now:O} [{origem}] {e}{Environment.NewLine}");
        }
        catch (Exception) { /* registrar o erro nunca pode causar outro erro */ }
    }

    private async Task Consultar()
    {
        if (_consultando || _vm is null) return;
        _consultando = true;
        try { await _vm.AtualizarAsync(); }
        catch (Exception) { /* a tela já mostra "serviço indisponível"; a próxima consulta tenta de novo */ }
        finally { _consultando = false; }
    }

    private void AbrirJanela()
    {
        if (_janela is null) return;
        _janela.Show();
        if (_janela.WindowState == WindowState.Minimized) _janela.WindowState = WindowState.Normal;
        var eraTopo = _janela.Topmost;
        _janela.Topmost = true;
        _janela.Activate();
        _janela.Topmost = eraTopo;
        _janela.Focus();
    }

    private void Sair()
    {
        if (_janela is not null) _janela.SaindoDeVerdade = true;
        if (_aviso is not null) { _aviso.SaindoDeVerdade = true; _aviso.Close(); }
        _bandeja?.Dispose();
        _instanciaUnica?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _bandeja?.Dispose();
        _instanciaUnica?.Dispose();
        base.OnExit(e);
    }
}

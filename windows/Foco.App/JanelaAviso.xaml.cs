using System.Windows;
using System.Windows.Threading;
using Foco.Nucleo;

namespace Foco.App;

/// <summary>Notificação visual flutuante ("Bloqueado até HH:MM") sem roubar foco nem ter botão de parar sessão.</summary>
public partial class JanelaAviso : Window
{
    private readonly DispatcherTimer _tempo = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly AvisoBloqueioViewModel _vm;

    public JanelaAviso(AvisoBloqueioViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        _tempo.Tick += (_, _) => { _tempo.Stop(); Hide(); vm.Dispensar(); };
    }

    public bool SaindoDeVerdade { get; set; }

    public void Exibir()
    {
        UpdateLayout();
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 16;
        Top = area.Bottom - (ActualHeight > 0 ? ActualHeight : 130) - 16;
        _tempo.Stop();
        if (!IsVisible) Show();
        _tempo.Start();
    }

    private void AoFechar(object sender, RoutedEventArgs e)
    {
        _tempo.Stop();
        Hide();
        _vm.Dispensar();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!SaindoDeVerdade) { e.Cancel = true; Hide(); }
        base.OnClosing(e);
    }
}

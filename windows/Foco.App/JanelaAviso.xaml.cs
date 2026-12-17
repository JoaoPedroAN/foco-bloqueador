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

    public static (double Left, double Top) CalcularPosicao(Rect areaTrabalho, double largura, double altura)
    {
        var w = largura > 0 ? largura : 390;
        var h = altura > 0 ? altura : 130;
        return (Math.Max(areaTrabalho.Left, areaTrabalho.Right - w - 16),
                Math.Max(areaTrabalho.Top, areaTrabalho.Bottom - h - 16));
    }

    public void Exibir()
    {
        _tempo.Stop();
        if (!IsVisible) Show();
        UpdateLayout();
        var (left, top) = CalcularPosicao(
            SystemParameters.WorkArea,
            ActualWidth > 0 ? ActualWidth : Width,
            ActualHeight > 0 ? ActualHeight : 130);
        Left = left;
        Top = top;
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

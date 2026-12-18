using System.Windows;
using System.Windows.Controls;
using Foco.Nucleo;

namespace Foco.App;

/// <summary>A janela do Foco. Não há botão de parar nem de cancelar sessão em lugar nenhum.</summary>
public partial class JanelaPrincipal : Window
{
    private readonly PrincipalViewModel _vm;

    public JanelaPrincipal(PrincipalViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        Title = Limites.EhBuildDev ? "Foco (DEV)" : "Foco";
    }

    private void Novo(object sender, RoutedEventArgs e) => _vm.Agenda.Indice = -1;
    private async void Salvar(object sender, RoutedEventArgs e) { await _vm.Agenda.SalvarAsync(); await _vm.Status.AtualizarAsync(); }
    private async void Apagar(object sender, RoutedEventArgs e) { await _vm.Agenda.ApagarAsync(); await _vm.Status.AtualizarAsync(); }
    private async void Desfazer(object sender, RoutedEventArgs e) { await _vm.Agenda.CancelarAsync(); await _vm.Status.AtualizarAsync(); }

    private void AoEscolherAtalho(object remetente, RoutedEventArgs e)
    {
        if (((FrameworkElement)remetente).Tag is AtalhoDuracao a) _vm.Inicio.EscolherAtalho(a.Duracao);
    }

    private void AoIniciar(object remetente, RoutedEventArgs e) => _vm.Inicio.PedirConfirmacao();
    private void AoVoltar(object remetente, RoutedEventArgs e) => _vm.Inicio.Voltar();
    private async void AoConfirmar(object remetente, RoutedEventArgs e) { await _vm.Inicio.ConfirmarAsync(); await _vm.Lista.CarregarAsync(); }
    private async void AoAdicionar(object remetente, RoutedEventArgs e) => await _vm.Lista.AdicionarAsync(_vm.Lista.NovoItem);
    private async void AoRemover(object remetente, RoutedEventArgs e) { if (((FrameworkElement)remetente).Tag is string d) await _vm.Lista.RemoverDominioAsync(d); }
    private async void AoRemoverProcesso(object remetente, RoutedEventArgs e) { if (((FrameworkElement)remetente).Tag is string p) await _vm.Lista.RemoverProcessoAsync(p); }
    private async void AoAlternarGrupo(object remetente, RoutedEventArgs e) { if (((FrameworkElement)remetente).Tag is string id) await _vm.Lista.AlternarGrupoAsync(id); }
    private async void AoAtualizarListas(object remetente, RoutedEventArgs e) => await _vm.Lista.AtualizarListasExternasAsync();

    /// <summary>Com sessão em andamento a janela só some para a bandeja (o contador continua lá); sem sessão ela fecha de verdade.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_vm.Status.SessaoAtiva && !SaindoDeVerdade) { e.Cancel = true; Hide(); }
        base.OnClosing(e);
    }

    public bool SaindoDeVerdade { get; set; }
}

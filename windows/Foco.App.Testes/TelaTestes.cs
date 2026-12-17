using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Foco.App;
using Foco.Nucleo;

namespace Foco.App.Testes;

/// <summary>Cliente do serviço falso para a janela (nada de pipe, nada de serviço).</summary>
public sealed class ClienteDeTela : IClienteServico
{
    public StatusRemoto Status { get; set; } = new(false, 0, null, false, false);
    public bool Indisponivel { get; set; }
    public ListaBloqueio Lista { get; set; } = ListaPadrao.Carregar(false);
    private void C() { if (Indisponivel) throw new ServicoIndisponivelException("sem serviço"); }
    public Task<StatusRemoto> StatusAsync() { C(); return Task.FromResult(Status); }
    public Task<RespostaIniciarRemota> IniciarSessaoAsync(int s) { C(); Status = new(true, s, DateTimeOffset.UtcNow.AddSeconds(s), false, false); return Task.FromResult(new RespostaIniciarRemota(true, null, Status)); }
    public Task<ListaBloqueio> LerListaAsync() { C(); return Task.FromResult(Lista); }
    public Task<RespostaRemota> AdicionarAsync(TipoItem t, string v) { C(); return Task.FromResult(new RespostaRemota(true, null)); }
    public Task<RespostaRemota> SalvarListaAsync(ListaBloqueio l) { C(); return Task.FromResult(new RespostaRemota(true, null)); }
}

public class TelaTestes
{
    private static readonly Regex Proibido = new(@"parar|cancelar|encerrar|desistir|interromper|finalizar|stop|sair da sess", RegexOptions.IgnoreCase);

    private sealed class Resultado { public List<string> Botoes = []; public List<string> Textos = []; public string? Png; }

    /// <summary>Roda numa thread STA: monta a janela com o estado pedido, anda pela árvore de UI Automation e (opcional) grava um PNG.</summary>
    private static Resultado Inspecionar(Action<ClienteDeTela> preparar, Func<PrincipalViewModel, Task>? depois = null, string? png = null)
    {
        var r = new Resultado();
        Exception? erro = null;
        var t = new Thread(() =>
        {
            try
            {
                var cliente = new ClienteDeTela(); preparar(cliente);
                var vm = new PrincipalViewModel(cliente, new RelogioMonotonicoReal(), Limites.Producao, () => DateTimeOffset.UtcNow);
                var janela = new JanelaPrincipal(vm);
                vm.AtualizarAsync().GetAwaiter().GetResult();
                depois?.Invoke(vm).GetAwaiter().GetResult();
                janela.Width = 560; janela.Height = 720;
                janela.Measure(new Size(560, 720)); janela.Arrange(new Rect(0, 0, 560, 720)); janela.UpdateLayout();
                Percorrer(UIElementAutomationPeer.CreatePeerForElement(janela), r);
                if (png is not null) r.Png = Renderizar(janela, png);
            }
            catch (Exception e) { erro = e; }
        });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        if (erro is not null) throw new Exception("falha ao montar a janela", erro);
        return r;
    }

    private static void Percorrer(AutomationPeer peer, Resultado r)
    {
        var nome = peer.GetName();
        var tipo = peer.GetAutomationControlType();
        if (peer.IsOffscreen()) return; // painel escondido não conta
        if (tipo == ControlType.Button) r.Botoes.Add(nome);
        else if (!string.IsNullOrWhiteSpace(nome)) r.Textos.Add(nome);
        var filhos = peer.GetChildren();
        if (filhos is null) return;
        foreach (var f in filhos) Percorrer(f, r);
    }

    private static string? Renderizar(Window janela, string arquivo)
    {
        var bmp = new RenderTargetBitmap((int)janela.Width, (int)janela.Height, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(janela);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
        Directory.CreateDirectory(Path.GetDirectoryName(arquivo)!);
        using var f = File.Create(arquivo); enc.Save(f);
        return arquivo;
    }

    private static string? PastaPng => Environment.GetEnvironmentVariable("FOCO_EVIDENCIAS_LOCAL");

    private static void NenhumBotaoProibido(Resultado r, string situacao)
    {
        Assert.NotEmpty(r.Botoes);
        foreach (var b in r.Botoes) Assert.False(Proibido.IsMatch(b), $"[{situacao}] botão proibido na tela: \"{b}\"");
    }

    // ---- "teste que prova" do plano ----
    [Fact]
    public void Tela_NaoExisteBotaoParar_ServicoIndisponivel()
    {
        var r = Inspecionar(c => c.Indisponivel = true, png: PastaPng is null ? null : Path.Combine(PastaPng, "03-janela-servico-indisponivel.png"));
        NenhumBotaoProibido(r, "serviço indisponível");
        Assert.Contains(r.Textos, t => t.Contains("serviço do Foco"));
    }

    [Fact]
    public void Tela_NaoExisteBotaoParar_EscolhendoDuracao()
    {
        var r = Inspecionar(_ => { });
        NenhumBotaoProibido(r, "escolhendo");
        Assert.Contains(r.Botoes, b => b.Contains("25 min"));
        Assert.Contains(r.Botoes, b => b.Contains("Iniciar sessão"));
    }

    [Fact]
    public void Tela_NaoExisteBotaoParar_Confirmando()
    {
        var r = Inspecionar(_ => { }, async vm => { vm.Inicio.EscolherAtalho(TimeSpan.FromMinutes(25)); vm.Inicio.PedirConfirmacao(); await Task.CompletedTask; });
        NenhumBotaoProibido(r, "confirmando");
        Assert.Contains(r.Botoes, b => b.Contains("Confirmar e iniciar"));
        Assert.Contains(r.Botoes, b => b == "Voltar");
        Assert.Contains(r.Textos, t => t.Contains("Não será possível parar até"));
    }

    [Fact]
    public void Tela_NaoExisteBotaoParar_SessaoAtiva_ComContagemEListaSoComAdicionar()
    {
        var r = Inspecionar(c => c.Status = new(true, 3000, DateTimeOffset.UtcNow.AddSeconds(3000), false, false),
            async vm => { await vm.Lista.CarregarAsync(); });
        NenhumBotaoProibido(r, "sessão ativa");
        Assert.DoesNotContain(r.Botoes, b => b.Contains("Iniciar sessão")); // não dá para iniciar outra
        Assert.Contains(r.Textos, t => Regex.IsMatch(t, @"^\d\d:\d\d:\d\d$")); // contagem regressiva
    }

    [Fact]
    public void Tela_SessaoAtiva_GeraPngDaContagem()
    {
        if (PastaPng is null) return; // só quando se pede evidência
        Inspecionar(c => c.Status = new(true, 2700, DateTimeOffset.UtcNow.AddSeconds(2700), false, false), png: Path.Combine(PastaPng, "03b-janela-sessao-ativa.png"));
        Assert.True(File.Exists(Path.Combine(PastaPng, "03b-janela-sessao-ativa.png")));
    }
}

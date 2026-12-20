using System.Diagnostics;
using System.Windows.Automation;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

public partial class ServicoSistemaTestes
{
    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task W07_Loja() => MedirLoja(false);

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_LojaEdge() => MedirLoja(true);

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_InstagramEdge() => MedirLoja(true, "Instagram");

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_TikTokEdge() => MedirLoja(true, "TikTok");

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_LadoALadoEdge() => MedirLoja(true, ladoALado: true);

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_RetomarEdge() => MedirLoja(true, retomar: true);

    private async Task MedirLoja(bool extensao, string? alvo = null, bool ladoALado = false, bool retomar = false)
    {
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        var nomes = alvo == null ? new[] { "Instagram", "TikTok", "Telegram" } : new[] { alvo };
        var log = Path.Combine(PastaEvidencias!, "loja.log");
        var falhas = new List<string>();
        void Abrir(string nome)
        {
            var id = Environment.GetEnvironmentVariable("FOCO_LOJA_" + nome);
            if (string.IsNullOrEmpty(id)) { falhas.Add(nome + " sem atalho"); return; }
            Assert.Matches(@"^[A-Za-z0-9_.!-]+$", id);
            using var processo = Process.Start("explorer.exe", @"shell:AppsFolder\" + id);
        }
        var anteriores = new HashSet<int>();
        void Organizar()
        {
            if (!ladoALado) return;
            var tela = AutomationElement.RootElement.Current.BoundingRectangle;
            foreach (var nome in nomes.Take(2))
            {
                int i = 0;
                foreach (AutomationElement janela in AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition))
                {
                    if (!janela.Current.Name.Contains(nome, StringComparison.OrdinalIgnoreCase)) continue;
                    using var p = Process.GetProcessById(janela.Current.ProcessId);
                    if (p.ProcessName != "msedge") continue;
                    var mover = (TransformPattern)janela.GetCurrentPattern(TransformPattern.Pattern);
                    mover.Resize(tela.Width / 2, tela.Height * 0.65);
                    mover.Move(nome == "Instagram" ? 0 : tela.Width / 2, i++ * 80);
                }
                File.AppendAllText(log, $"{nome} reposicionadas={i}\n");
            }
        }
        bool Medir(string nome, string fase)
        {
            int recargas = 0, controles = 0, novasComDocumento = 0, protegidas = 0, modais = 0, erros = 0, documentos = 0;
            var hosts = new List<string>();
            foreach (AutomationElement janela in AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition))
            {
                try
                {
                    if (!janela.Current.Name.Contains(nome, StringComparison.OrdinalIgnoreCase)) continue;
                    using var processo = Process.GetProcessById(janela.Current.ProcessId);
                    var exe = processo.ProcessName.ToLowerInvariant();
                    if (extensao && exe == "msedge")
                    {
                        var handle = janela.Current.NativeWindowHandle;
                        if (fase != "depois") anteriores.Add(handle);
                        var antesFoco = janela.FindFirst(TreeScope.Descendants, new PropertyCondition(
                            AutomationElement.NameProperty, "Foco — acesso pausado até o fim da sessão.")) != null;
                        File.AppendAllText(log, $"{nome} {fase} janela={handle} modalAntesDoFoco={antesFoco}\n");
                        if (retomar && fase is "durante" or "nova abertura" or "depois")
                        {
                            var w = (WindowPattern)janela.GetCurrentPattern(WindowPattern.Pattern);
                            w.SetWindowVisualState(WindowVisualState.Maximized);
                        }
                        try { janela.SetFocus(); }
                        catch (InvalidOperationException) { }
                        Thread.Sleep(fase == "expiração" || fase == "depois" ? 120 : 750);
                        bool Tem(string texto) => janela.FindFirst(TreeScope.Descendants,
                            new PropertyCondition(AutomationElement.NameProperty, texto)) is { } elemento &&
                            !elemento.Current.IsOffscreen;
                        var modal = Tem("Foco — acesso pausado até o fim da sessão.");
                        var erro = Tem("ERR_BLOCKED_BY_CLIENT");
                        if (Tem("Log in") || Tem("Sign up") || Tem("For You") || Tem("Log In")) controles++;
                        if (erro && fase == "expiração")
                        {
                            // Exercita a recarga normal do aplicativo apenas após o fim.
                            var botao = janela.FindFirst(TreeScope.Descendants, new AndCondition(
                                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                                new OrCondition(new PropertyCondition(AutomationElement.NameProperty, "Reload"),
                                    new PropertyCondition(AutomationElement.NameProperty, "Refresh"),
                                    new PropertyCondition(AutomationElement.NameProperty, "Refresh (Ctrl+R)"))));
                            if (botao != null && botao.TryGetCurrentPattern(InvokePattern.Pattern, out var acao))
                            {
                                ((InvokePattern)acao).Invoke();
                                recargas++;
                            }
                        }
                        if (modal) modais++;
                        if (erro) erros++;
                        if (modal || erro) protegidas++;
                        if (janela.FindFirst(TreeScope.Descendants, new PropertyCondition(
                            AutomationElement.ControlTypeProperty, ControlType.Document)) != null)
                        {
                            documentos++;
                            if (!anteriores.Contains(handle) && !modal && !erro) novasComDocumento++;
                        }
                    }
                    hosts.Add(exe is "msedge" or "msedgewebview2" or "telegram" or "instagram" or "tiktok" or "applicationframehost" ? exe : "outro");
                }
                catch (ElementNotAvailableException) { }
                catch (ArgumentException) { }
            }
            var qtd = Process.GetProcessesByName(nome).Length;
            File.AppendAllText(log, $"{nome} {fase} janelas={hosts.Count} hosts={string.Join(",",hosts)} processos={qtd} protegidas={protegidas} modais={modais} erros={erros} documentos={documentos} novasComDocumento={novasComDocumento} recargas={recargas} controles={controles}\n");
            if (extensao && nome != "Telegram" && fase is "durante" or "nova abertura")
                return hosts.Count == 0 || protegidas != hosts.Count || qtd > 0;
            if (extensao && nome != "Telegram" && fase == "depois" && novasComDocumento == 0)
                falhas.Add(nome + " sem documento novo confirmado");
            return (hosts.Count > 0 || qtd > 0) && protegidas == 0;
        }
        await _s.UsarListaDeProducao();
        if (extensao)
            File.AppendAllText(log, $"pontes={Process.GetProcessesByName("Foco.PonteFirefox").Length}\n");
        foreach (var nome in nomes) { Abrir(nome); await Task.Delay(3000); }
        Organizar();
        await Task.Delay(18000);
        foreach (var nome in nomes) if (!Medir(nome,"antes")) falhas.Add(nome + " sem controle");
        await _s.GarantirSessao();
        await Task.Delay(3000);
        foreach (var nome in nomes)
        {
            if (Medir(nome,"durante")) falhas.Add(nome + " janela ou processo presente");
            Abrir(nome);
        }
        await Task.Delay(3000);
        Organizar();
        foreach (var nome in nomes) if (Medir(nome,"nova abertura")) falhas.Add(nome + " reabertura");
        Assert.True((await _s.Status()).GetProperty("ativa").GetBoolean());
        await _s.EsperarSemBloqueioAsync();
        var liberacao = Stopwatch.StartNew();
        await Task.Delay(700);
        foreach (var nome in nomes) Medir(nome, "sem recarga");
        File.AppendAllText(log, $"antesRecargaMs={liberacao.ElapsedMilliseconds}\n");
        foreach (var nome in nomes) Medir(nome, "expiração");
        foreach (var nome in nomes) Abrir(nome);
        await Task.Delay(4000);
        Organizar();
        await Task.Delay(1500);
        foreach (var nome in nomes) if (!Medir(nome,"depois")) falhas.Add(nome + " sem retorno");
        File.AppendAllText(log, $"retornoMs={liberacao.ElapsedMilliseconds}\n");
        Assert.True(liberacao.Elapsed < TimeSpan.FromSeconds(15));
        Assert.True(falhas.Count == 0, string.Join(", ",falhas));
    }
}

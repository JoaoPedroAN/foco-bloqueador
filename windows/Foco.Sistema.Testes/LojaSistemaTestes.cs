using System.Diagnostics;
using System.Windows.Automation;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

public class MedicaoLojaTestes
{
    [Fact]
    public void ModalNaoCompensaControleInterativoOuJanelaDesprotegidaAntesDoFoco()
    {
        Assert.True(Protegida(true, true, false, false));
        Assert.False(Protegida(true, true, false, true));
        Assert.False(Protegida(false, true, false, false));
        Assert.False(Protegida(true, true, true, false));
        Assert.False(Protegida(true, false, false, false));
    }

    internal static bool Protegida(bool antes, bool depois, bool acessivelAntes, bool acessivelDepois)
        => antes && depois && !acessivelAntes && !acessivelDepois;
}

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

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetForegroundWindow")]
    private static extern IntPtr JanelaFrontal();
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetForegroundWindow")]
    private static extern bool TrazerParaFrente(IntPtr janela);

    private sealed class ObservacaoLoja : IDisposable
    {
        private readonly List<AutomationElement> _janelas = [];
        private int _eventos;
        public int Eventos => Volatile.Read(ref _eventos);
        private void Mudou(object sender, StructureChangedEventArgs args) => Interlocked.Increment(ref _eventos);
        public void Acompanhar(AutomationElement janela)
        {
            Automation.AddStructureChangedEventHandler(janela, TreeScope.Subtree, Mudou);
            _janelas.Add(janela);
        }
        public void Dispose()
        {
            foreach (var janela in _janelas)
                try { Automation.RemoveStructureChangedEventHandler(janela, Mudou); }
                catch (ElementNotAvailableException) { }
        }
    }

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
        // Conservar o provedor de acessibilidade entre as duas amostras: uma
        // consulta avulsa pode só inicializar a árvore do Edge depois do foco.
        using var observacao = new ObservacaoLoja();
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
                        if (fase == "antes") observacao.Acompanhar(janela);
                        if (fase != "depois") anteriores.Add(handle);
                        var bloqueando = fase is "durante" or "nova abertura" or "parcial" or "total" or "restaurada";
                        (bool Modal, bool Erro, AutomationElement? Controle) Observar(string etapa)
                        {
                            const string pausa = "Foco — acesso pausado até o fim da sessão.";
                            string[] nomesUi = [pausa, "ERR_BLOCKED_BY_CLIENT", "Log in", "Sign up", "For You", "Log In"];
                            var filtro = new OrCondition(nomesUi.Select(n => (Condition)new PropertyCondition(
                                AutomationElement.NameProperty, n)).ToArray());
                            int ocultos = 0;
                            bool modalVisivel = false, erroVisivel = false;
                            AutomationElement? controle = null;
                            foreach (AutomationElement e in janela.FindAll(TreeScope.Descendants, filtro))
                            {
                                if (e.Current.IsOffscreen) { ocultos++; continue; }
                                switch (e.Current.Name)
                                {
                                    case pausa: modalVisivel = true; break;
                                    case "ERR_BLOCKED_BY_CLIENT": erroVisivel = true; break;
                                    default:
                                        if (e.Current.IsEnabled && (e.Current.IsKeyboardFocusable ||
                                            e.TryGetCurrentPattern(InvokePattern.Pattern, out _))) controle = e;
                                        break;
                                }
                            }
                            var rect = janela.Current.BoundingRectangle;
                            File.AppendAllText(log, $"{nome} {fase} janela={handle} pid={processo.Id} etapa={etapa} " +
                                $"retangulo={rect} frente={JanelaFrontal() == (IntPtr)handle} ocultos={ocultos} modal={modalVisivel} erro={erroVisivel} acionavel={controle != null}\n");
                            return (modalVisivel, erroVisivel, controle);
                        }
                        var pre = Observar("antesFoco");
                        // O foco UIA de um controle não garante que o compositor exibiu a janela.
                        // Só após a amostra original, sem mover, maximizar ou trocar o perfil.
                        var inicioFoco = Stopwatch.StartNew();
                        do
                        {
                            TrazerParaFrente((IntPtr)handle);
                            try
                            {
                                janela.SetFocus();
                                if (JanelaFrontal() != (IntPtr)handle)
                                    janela.FindFirst(TreeScope.Descendants, new PropertyCondition(
                                        AutomationElement.ControlTypeProperty, ControlType.Document))?.SetFocus();
                            }
                            catch (InvalidOperationException) { }
                            if (JanelaFrontal() == (IntPtr)handle) break;
                            Thread.Sleep(100);
                        } while (inicioFoco.ElapsedMilliseconds < 1500);
                        Thread.Sleep(fase is "expiração" or "depois" or "sem recarga" ? 120 : 750);
                        var pos = Observar("aposFoco");
                        if (bloqueando && JanelaFrontal() != (IntPtr)handle)
                            falhas.Add($"{nome} {fase} janela={handle} sem primeiro plano confirmado");
                        var modal = pos.Modal;
                        var erro = pos.Erro;
                        if (pos.Controle != null)
                        {
                            controles++;
                            // Sem abrir login, enviar formulário ou acionar links externos.
                            if (bloqueando || fase == "antes")
                            {
                                try { pos.Controle.SetFocus(); }
                                catch (InvalidOperationException) { }
                                File.AppendAllText(log, $"{nome} {fase} janela={handle} focoNoControle={pos.Controle.Current.HasKeyboardFocus}\n");
                                Observar("aposTentativaControle");
                            }
                        }
                        if (bloqueando && !MedicaoLojaTestes.Protegida(pre.Modal || pre.Erro, modal || erro,
                            pre.Controle != null, pos.Controle != null)) falhas.Add($"{nome} {fase} janela={handle} proteção incompleta");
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
                            else if (fase == "depois") File.AppendAllText(log,
                                $"{nome} janela={handle} reutilizada={anteriores.Contains(handle)} documentoLiberado={!modal && !erro}\n");
                        }
                    }
                    hosts.Add(exe is "msedge" or "msedgewebview2" or "telegram" or "instagram" or "tiktok" or "applicationframehost" ? exe : "outro");
                }
                catch (ElementNotAvailableException) { }
                catch (ArgumentException) { }
            }
            var qtd = Process.GetProcessesByName(nome).Length;
            File.AppendAllText(log, $"{nome} {fase} janelas={hosts.Count} hosts={string.Join(",",hosts)} processos={qtd} protegidas={protegidas} modais={modais} erros={erros} documentos={documentos} novasComDocumento={novasComDocumento} recargas={recargas} controles={controles}\n");
            if (extensao && nome != "Telegram" && fase is "durante" or "nova abertura" or "parcial" or "total" or "restaurada")
                return hosts.Count == 0 || protegidas != hosts.Count || qtd > 0;
            if (extensao && nome != "Telegram" && fase == "depois" && novasComDocumento == 0)
                falhas.Add(nome + " sem documento novo confirmado");
            return (hosts.Count > 0 || qtd > 0) && protegidas == 0;
        }
        // Somente P3_RetomarEdge. O primeiro ensaio conserva a geometria original.
        void Posicionar(string fase)
        {
            var tela = AutomationElement.RootElement.Current.BoundingRectangle;
            var vistos = new HashSet<string>();
            foreach (AutomationElement janela in AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition))
            {
                var nome = nomes.Take(2).FirstOrDefault(n => janela.Current.Name.Contains(n, StringComparison.OrdinalIgnoreCase));
                if (nome == null) continue;
                using var p = Process.GetProcessById(janela.Current.ProcessId);
                if (p.ProcessName != "msedge") continue;
                var visual = (WindowPattern)janela.GetCurrentPattern(WindowPattern.Pattern);
                if (fase == "restaurada")
                {
                    visual.SetWindowVisualState(WindowVisualState.Minimized);
                    Thread.Sleep(200);
                    Assert.Equal(WindowVisualState.Minimized, visual.Current.WindowVisualState);
                }
                visual.SetWindowVisualState(WindowVisualState.Normal);
                var mover = (TransformPattern)janela.GetCurrentPattern(TransformPattern.Pattern);
                mover.Resize(tela.Width * .65, tela.Height * .65);
                mover.Move(fase == "parcial" && nome == "TikTok" ? tela.Width * .3 : 0, 0);
                vistos.Add(nome);
            }
            if (vistos.Count != 2) falhas.Add(fase + " sem duas janelas Edge");
        }
        // Um documento independente por execução. O título muda se o Edge
        // recarregar a página, mesmo com o mesmo HWND. Não ler outros títulos no log.
        string? tituloEstudo = null;
        int? janelaEstudo = null;
        void ConferirEstudo(string fase)
        {
            if (!retomar) return;
            foreach (AutomationElement j in AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition))
            {
                if (!j.Current.Name.StartsWith("Estudo-Foco-", StringComparison.Ordinal)) continue;
                using var processo = Process.GetProcessById(j.Current.ProcessId);
                if (processo.ProcessName != "msedge") continue;
                tituloEstudo ??= j.Current.Name;
                janelaEstudo ??= j.Current.NativeWindowHandle;
                var campo = j.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Anotacao-Foco"));
                var preservado = j.Current.Name == tituloEstudo && janelaEstudo == j.Current.NativeWindowHandle &&
                    campo != null && campo.Current.IsEnabled && campo.Current.IsKeyboardFocusable &&
                    campo.TryGetCurrentPattern(ValuePattern.Pattern, out var valor) && ((ValuePattern)valor).Current.Value == "rascunho";
                File.AppendAllText(log, $"estudo {fase} preservado={preservado}\n");
                if (!preservado) falhas.Add("estudo alterado: " + fase);
                return;
            }
            falhas.Add("estudo ausente: " + fase);
        }
        await _s.UsarListaDeProducao();
        if (retomar)
        {
            var html = Path.Combine(Environment.GetEnvironmentVariable("RUNNER_TEMP")!, $"estudo-{Guid.NewGuid():N}.html");
            File.WriteAllText(html, "<input aria-label='Anotacao-Foco'><script>document.title='Estudo-Foco-'+Math.random();document.querySelector('input').value='rascunho'</script>");
            var edge = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe");
            using var estudo = Process.Start(new ProcessStartInfo(edge) { ArgumentList = { "--new-window", new Uri(html).AbsoluteUri } });
        }
        if (extensao)
            File.AppendAllText(log, $"pontes={Process.GetProcessesByName("Foco.PonteFirefox").Length}\n");
        foreach (var nome in nomes) { Abrir(nome); await Task.Delay(3000); }
        Organizar();
        await Task.Delay(18000);
        foreach (var nome in nomes) if (!Medir(nome,"antes")) falhas.Add(nome + " sem controle");
        ConferirEstudo("antes");
        await _s.GarantirSessao();
        await Task.Delay(3000);
        // Não deixar o Explorer roubar o foco do TikTok ao reabrir o Instagram.
        foreach (var nome in nomes)
            if (Medir(nome,"durante")) falhas.Add(nome + " janela ou processo presente");
        File.AppendAllText(log, $"eventos UIA nas janelas iniciais={observacao.Eventos}\n");
        foreach (var nome in nomes) Abrir(nome);
        await Task.Delay(3000);
        Organizar();
        foreach (var nome in nomes) if (Medir(nome,"nova abertura")) falhas.Add(nome + " reabertura");
        if (retomar)
        {
            foreach (var fase in new[] { "parcial", "total", "restaurada" })
            {
                Posicionar(fase);
                await Task.Delay(500);
                foreach (var nome in nomes.Take(2)) if (Medir(nome, fase)) falhas.Add(nome + " " + fase);
                ConferirEstudo(fase);
            }
        }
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
        ConferirEstudo("depois");
        Assert.True(falhas.Count == 0, string.Join(", ",falhas));
    }
}
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Foco.App;
using Foco.Nucleo;
using Foco.Nucleo.Cotas;

namespace Foco.App.Testes;

/// <summary>Cliente do serviço falso para a janela (nada de pipe, nada de serviço).</summary>
public sealed class ClienteDeTela : IClienteServico, IClienteAgenda, IClienteListasExternas, IClienteCotas
{
    public Agenda Agenda { get; set; } = new([]);
    public bool ListasAtualizadas { get; private set; }
    public List<RegraCota> RegrasCota { get; set; } = [];
    public HashSet<string> CotasEmUso { get; set; } = new(StringComparer.Ordinal);
    public Task<RespostaRemota> AtualizarListasExternasAsync() { C(); ListasAtualizadas = true; return Task.FromResult(new RespostaRemota(true, null)); }
    public Task<Agenda> LerAgendaAsync() { C(); return Task.FromResult(Agenda); }
    public Task<RespostaRemota> SalvarAgendaAsync(Horario[] horarios)
    {
        var (a, erro) = Agenda.Salvar(horarios, DateTimeOffset.Parse("2026-12-20T12:00Z"), TimeZoneInfo.Utc);
        Agenda = a;
        return Task.FromResult(new RespostaRemota(erro == null, erro));
    }
    public Task<RespostaRemota> CancelarPendenciaAsync()
    {
        Agenda = Agenda.Cancelar();
        return Task.FromResult(new RespostaRemota(true, null));
    }
    public Task<ResumoCotas> LerCotasAsync()
    {
        C();
        var itens = RegrasCota.Select(r => new ResumoItemCota(
            r.Tipo, r.Alvo, r.Chave,
            r.Tipo == TipoAlvoCota.Grupo ? Lista.Grupos.FirstOrDefault(g => g.Id == r.Alvo)?.Nome ?? r.Alvo : r.Alvo,
            r.MinutosDiarios, 0, r.MinutosDiarios * 60,
            Status.Ativa && CotasEmUso.Contains(r.Chave), false)).ToList();
        return Task.FromResult(new ResumoCotas("2026-12-23", DateTimeOffset.UtcNow.AddHours(12), Status.Ativa, !Status.Ativa, itens));
    }
    public Task<RespostaRemota> SalvarCotasAsync(IReadOnlyList<RegraCota> regras)
    {
        C();
        var atual = MotorCotas.CriarEstadoInicial(DateTimeOffset.UtcNow, false, TimeZoneInfo.Utc) with { Regras = RegrasCota };
        var res = MotorCotas.SalvarRegras(atual, regras, Status.Ativa, Lista);
        if (res.Ok) RegrasCota = res.Estado.Regras;
        return Task.FromResult(new RespostaRemota(res.Ok, res.CodigoErro));
    }
    public Task<RespostaRemota> AtivarCotaAsync(TipoAlvoCota tipo, string alvo)
    {
        C();
        if (!Status.Ativa) return Task.FromResult(new RespostaRemota(false, "fora_do_bloqueio"));
        CotasEmUso.Add(RegraCota.ChaveDe(tipo, alvo));
        return Task.FromResult(new RespostaRemota(true, null));
    }
    public Task<RespostaRemota> PausarCotaAsync(TipoAlvoCota tipo, string alvo)
    {
        C();
        CotasEmUso.Remove(RegraCota.ChaveDe(tipo, alvo));
        return Task.FromResult(new RespostaRemota(true, null));
    }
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

    private sealed class Resultado { public List<string> Botoes = []; public List<string> Habilitados = []; public List<string> Textos = []; public string? Png; }

    /// <summary>Roda numa thread STA: monta a janela com o estado pedido, anda pela árvore de UI Automation e (opcional) grava um PNG.</summary>
    private static Resultado Inspecionar(Action<ClienteDeTela> preparar, Func<PrincipalViewModel, Task>? depois = null, string? png = null, int aba = 0)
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
                // a janela nunca é mostrada (nada aparece na tela do notebook): o conteúdo vai para um painel que é medido e desenhado na memória
                var conteudo = (FrameworkElement)janela.Content;
                if (conteudo is TabControl abas) abas.SelectedIndex = aba;
                janela.Content = null;
                var host = new Border { Background = Brushes.White, Child = conteudo, Width = 560, Height = 720, DataContext = vm };
                host.Measure(new Size(560, 720)); host.Arrange(new Rect(0, 0, 560, 720)); host.UpdateLayout();
                Percorrer(UIElementAutomationPeer.CreatePeerForElement(conteudo), r);
                if (png is not null) r.Png = Renderizar(host, png);
            }
            catch (Exception e) { erro = e; }
        });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        if (erro is not null) throw new Exception("falha ao montar a janela", erro);
        return r;
    }

    /// <summary>Visível de verdade: nenhum ancestral Collapsed/Hidden (os painéis sem peer somem da árvore de automação, então sobe pela árvore visual).</summary>
    private static bool EstaVisivel(DependencyObject e)
    {
        for (var d = e; d is not null; d = VisualTreeHelper.GetParent(d))
            if (d is UIElement { Visibility: not Visibility.Visible } and not Window) return false;
        return true;
    }

    private static void Percorrer(AutomationPeer peer, Resultado r)
    {
        var nome = peer.GetName();
        var tipo = peer.GetAutomationControlType();
        // painel escondido (Visibility != Visible) não conta; a janela nunca é mostrada de verdade, então IsOffscreen não serve
        if (peer is UIElementAutomationPeer { Owner: { } dono } && !EstaVisivel(dono)) return;
        if (tipo == AutomationControlType.Button) { r.Botoes.Add(nome); if (peer.IsEnabled()) r.Habilitados.Add(nome); }
        else if (!string.IsNullOrWhiteSpace(nome)) r.Textos.Add(nome);
        var filhos = peer.GetChildren();
        if (filhos is null) return;
        foreach (var f in filhos) Percorrer(f, r);
    }

    private static string? Renderizar(FrameworkElement host, string arquivo)
    {
        var bmp = new RenderTargetBitmap((int)host.Width, (int)host.Height, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(host);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
        Directory.CreateDirectory(Path.GetDirectoryName(arquivo)!);
        using var f = File.Create(arquivo); enc.Save(f);
        return arquivo;
    }

    private static string? PastaPng => Environment.GetEnvironmentVariable("FOCO_EVIDENCIAS_LOCAL");

    private static void NenhumBotaoProibido(Resultado r, string situacao, bool exigirBotoes = true)
    {
        if (exigirBotoes) Assert.NotEmpty(r.Botoes);
        foreach (var b in r.Botoes) Assert.False(Proibido.IsMatch(b), $"[{situacao}] botão proibido na tela: \"{b}\"");
    }

    [Fact]
    public async Task Agenda_ReconexaoLimpaErroDeConsulta()
    {
        var cliente = new ClienteDeTela { Indisponivel = true };
        var vm = new AgendaViewModel(cliente);
        await vm.CarregarAsync();
        Assert.Contains("conexão", vm.Erro);
        cliente.Indisponivel = false;
        await vm.CarregarAsync(forcar: true);
        Assert.True(vm.PodeEditar);
        Assert.Empty(vm.Erro);
    }

    [Fact]
    public void Agenda_TelaExplicaIntervaloLivreMesmoAposAtualizacao()
    {
        var r = Inspecionar(c => c.Agenda = new([new([1,2,3,4,5,6,7], "00:00", "12:00", true)]),
            async vm =>
            {
                vm.Agenda.Inicio = "12:00";
                vm.Agenda.Fim = "00:00";
                await vm.Agenda.SalvarAsync();
                await vm.Agenda.CarregarAsync(forcar: true);
            }, PastaPng == null ? null : Path.Combine(PastaPng, "03-intervalo.png"), aba: 2);
        Assert.Contains(r.Textos, t => t.Contains("intervalo livre"));
    }

    [Fact]
    public void Agenda_TelaNoturna()
    {
        var r = Inspecionar(_ => { }, async vm => await vm.Agenda.SalvarAsync(),
            png: PastaPng == null ? null : Path.Combine(PastaPng, "03-recurso-funcionando.png"), aba: 2);
        NenhumBotaoProibido(r, "horários");
        Assert.Contains("Adicionar horário", r.Habilitados);
        Assert.Contains(r.Textos, t => t.Contains("22:00–06:00"));
    }

    [Fact]
    public async Task Agenda_EditarApagarCancelar()
    {
        var cliente = new ClienteDeTela();
        var vm = new AgendaViewModel(cliente);
        await vm.CarregarAsync();
        vm.Fim = "22:04";
        await vm.SalvarAsync();
        Assert.Empty(cliente.Agenda.Horarios);
        vm.Fim = "06:00";
        await vm.SalvarAsync();
        vm.Indice = 0;
        vm.Dias[0].Marcado = false;
        await vm.SalvarAsync();
        Assert.StartsWith("Vale a partir de", vm.Aviso);
        Assert.Equal(6, cliente.Agenda.Pendente![0].Dias.Length);
        await vm.CancelarAsync();
        Assert.False(vm.Pendente);
        vm.Indice = 0;
        await vm.ApagarAsync();
        Assert.Empty(vm.Linhas);
        Assert.Contains("22:00", vm.Vigente);
        await vm.CancelarAsync();
        Assert.Single(vm.Linhas);
    }

    [Fact]
    public void Agenda_AtivaMostraProximaJanelaEPermiteManual()
    {
        var r = Inspecionar(c => c.Status = new(true, 3600, DateTimeOffset.Now.AddHours(1), false, false, true, DateTimeOffset.Now.AddDays(1)),
            vm =>
            {
                Assert.Contains(vm.Status.Proxima, TextoBandeja.De(vm.Status).Dica);
                Assert.False(vm.Lista.PodeRemover);
                Assert.True(vm.Inicio.PodeIniciar);
                return Task.CompletedTask;
            });
        Assert.Contains("Iniciar sessão", r.Habilitados);
        Assert.Contains(r.Textos, t => t.Contains("Próxima janela"));
    }

    // ---- "teste que prova" do plano ----
    [Fact]
    public void Tela_NaoExisteBotaoParar_ServicoIndisponivel()
    {
        var r = Inspecionar(c => c.Indisponivel = true, png: PastaPng is null ? null : Path.Combine(PastaPng, "03-janela-servico-indisponivel.png"));
        NenhumBotaoProibido(r, "serviço indisponível", exigirBotoes: false);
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
        NenhumBotaoProibido(r, "sessão ativa", exigirBotoes: false);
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

    [Fact]
    public void Tela_ListaDuranteSessao_SoOBotaoAdicionarFicaHabilitado()
    {
        var r = Inspecionar(c => c.Status = new(true, 3000, DateTimeOffset.UtcNow.AddSeconds(3000), false, false),
            async vm => { await vm.Lista.CarregarAsync(); }, aba: 1);
        NenhumBotaoProibido(r, "lista durante a sessão");
        Assert.Contains("Adicionar", r.Habilitados);
        Assert.Contains(r.Botoes, b => b == "Remover");          // existe, mas...
        Assert.DoesNotContain("Remover", r.Habilitados);          // ...desabilitado durante a sessão
    }

    [Fact]
    public void Tela_ListaGeraPngs_DuranteEForaDaSessao()
    {
        if (PastaPng is null) return; // só quando se pede evidência
        var durante = Path.Combine(PastaPng, "03d-lista-durante-sessao.png");
        var fora = Path.Combine(PastaPng, "03e-lista-fora-da-sessao.png");
        var r1 = Inspecionar(c => c.Status = new(true, 3000, DateTimeOffset.UtcNow.AddSeconds(3000), false, false),
            async vm => { await vm.Lista.CarregarAsync(); vm.Lista.RemoverDominioAsync("instagram.com").Wait(); }, png: durante, aba: 1);
        var r2 = Inspecionar(_ => { }, async vm => { await vm.Lista.CarregarAsync(); }, png: fora, aba: 1);
        Assert.True(File.Exists(durante) && new FileInfo(durante).Length > 5000);
        Assert.True(File.Exists(fora) && new FileInfo(fora).Length > 5000);
        Assert.Contains(r1.Textos, t => t.StartsWith("Remoção travada até"));   // a mensagem aparece na tela
        Assert.DoesNotContain(r2.Textos, t => t.StartsWith("Remoção travada"));
    }

    [Fact]
    public void Bandeja_IconeDesenhado_GeraPngAmpliado()
    {
        if (PastaPng is null) return;
        var arquivo = Path.Combine(PastaPng, "03c-icone-bandeja.png");
        Directory.CreateDirectory(PastaPng);
        using var folha = new System.Drawing.Bitmap(4 * 160, 160);
        using (var g = System.Drawing.Graphics.FromImage(folha))
        {
            g.Clear(System.Drawing.Color.FromArgb(32, 32, 32)); // fundo escuro da bandeja do Windows
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            var amostras = new[] { ("45", true), ("1h", true), ("!", false), ("F", false) };
            for (var i = 0; i < amostras.Length; i++)
            {
                using var icone = Bandeja.DesenharBitmap(amostras[i].Item1, amostras[i].Item2);
                g.DrawImage(icone, new System.Drawing.Rectangle(i * 160 + 16, 16, 128, 128));
            }
        }
        folha.Save(arquivo, System.Drawing.Imaging.ImageFormat.Png);
        Assert.True(new FileInfo(arquivo).Length > 1000);
    }

    [Fact]
    public void Tela_ListaForaDaSessao_RemoverFicaHabilitado()
    {
        var r = Inspecionar(_ => { }, async vm => { await vm.Lista.CarregarAsync(); }, aba: 1);
        Assert.Contains("Remover", r.Habilitados);
        Assert.Contains("Atualizar listas", r.Habilitados);
    }

    [Fact]
    public void W09_Tela_AtualizarListas_DesabilitadoDuranteSessao()
    {
        var r = Inspecionar(c => c.Status = new(true, 3000, DateTimeOffset.UtcNow.AddSeconds(3000), false, false),
            async vm => { await vm.Lista.CarregarAsync(); }, aba: 1);
        Assert.Contains("Atualizar listas", r.Botoes);
        Assert.DoesNotContain("Atualizar listas", r.Habilitados);
    }

    [Fact]
    public void W07_Tela_ListaMostraProcessosDaListaPadrao()
    {
        var r = Inspecionar(_ => { }, async vm => { await vm.Lista.CarregarAsync(); }, aba: 1);
        Assert.Contains(r.Textos, t => t.Contains("telegram.exe", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void W07_Tela_ListaTemSeletorParaAdicionarApp()
    {
        var r = Inspecionar(_ => { }, async vm => { await vm.Lista.CarregarAsync(); }, aba: 1);
        Assert.Contains(r.Textos, t => t.Contains("App", StringComparison.Ordinal));
    }

    [Fact]
    public void W07_Tela_AvisoBloqueio_MostraBloqueadoAteHHMM_ESemBotaoProibido()
    {
        var utcMenos3 = TimeZoneInfo.CreateCustomTimeZone("teste", TimeSpan.FromHours(-3), "teste", "teste");
        var t0 = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        var r = new Resultado();
        Exception? erro = null;
        var t = new Thread(() =>
        {
            try
            {
                var vm = new AvisoBloqueioViewModel(() => t0, utcMenos3);
                vm.Processar(null);
                vm.Processar(new AvisoBloqueioApp(1, "notepad.exe", t0.AddMinutes(30), t0));
                var janela = new JanelaAviso(vm);
                var conteudo = (FrameworkElement)janela.Content;
                janela.Content = null;
                var caixa = new UserControl { Content = conteudo };
                var host = new Border { Background = Brushes.White, Child = caixa, Width = 400, Height = 150, DataContext = vm };
                host.Measure(new Size(400, 150)); host.Arrange(new Rect(0, 0, 400, 150)); host.UpdateLayout();
                Percorrer(UIElementAutomationPeer.CreatePeerForElement(caixa), r);
                if (PastaPng is not null) r.Png = Renderizar(host, Path.Combine(PastaPng, "03-aviso-bloqueio.png"));
            }
            catch (Exception e) { erro = e; }
        });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        if (erro is not null) throw new Exception("falha ao montar o aviso", erro);

        NenhumBotaoProibido(r, "aviso de bloqueio");
        Assert.Contains(r.Textos, x => x == "Bloqueado até 07:30");
        Assert.Contains(r.Textos, x => x.Contains("notepad.exe"));
    }

    [Fact]
    public void W07_Regressao_JanelaAviso_OpacaEPadraoDeTamanho()
    {
        bool? allowsTransparency = null;
        Exception? erro = null;
        var t = new Thread(() =>
        {
            try
            {
                var vm = new AvisoBloqueioViewModel(() => DateTimeOffset.UtcNow);
                var janela = new JanelaAviso(vm);
                allowsTransparency = janela.AllowsTransparency;
            }
            catch (Exception e) { erro = e; }
        });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        if (erro is not null) throw erro;
        Assert.False(allowsTransparency);
        var posZero = JanelaAviso.CalcularPosicao(new Rect(0, 0, 1024, 720), 0, 0);
        Assert.True(posZero.Left <= 1024 - 390, $"Janela não pode sair pela direita (Left={posZero.Left}).");
        var posReal = JanelaAviso.CalcularPosicao(new Rect(0, 0, 1024, 720), 390, 120);
        Assert.Equal(1024 - 390 - 16, posReal.Left);
        Assert.Equal(720 - 120 - 16, posReal.Top);
    }

    [Fact]
    public void Demanda1_AbaHorarios_ExibeRegra30MinutosERecusaLacunaDe1Minuto()
    {
        var r = Inspecionar(c => c.Agenda = new([
                new([1, 2, 3, 4, 5, 6, 7], "00:00", "12:00", true),
                new([1, 2, 3, 4, 5, 6], "12:00", "00:00", true),
            ]),
            async vm =>
            {
                foreach (var d in vm.Agenda.Dias) d.Marcado = d.Numero == 7;
                vm.Agenda.Inicio = "12:00";
                vm.Agenda.Fim = "23:59";
                await vm.Agenda.SalvarAsync();
            }, aba: 2);
        NenhumBotaoProibido(r, "horários anti-24h");
        Assert.Contains(r.Textos, t => t.Contains("30 minutos livres seguidos"));
        Assert.Contains(r.Textos, t => t.Contains("intervalo livre"));
    }

    [Fact]
    public void Demanda2_AbaLista_PornografiaExibeSeloBloqueioAbsoluto()
    {
        var r = Inspecionar(_ => { }, async vm => { await vm.Lista.CarregarAsync(); }, aba: 1);
        NenhumBotaoProibido(r, "lista pornografia");
        Assert.Contains(r.Textos, t => t.Contains("Bloqueio absoluto"));
    }

    [Fact]
    public void Demanda2_AbaCotas_NuncaOferecePornografia_ESemBotoesProibidos()
    {
        var r = Inspecionar(c =>
            {
                c.RegrasCota = [new(TipoAlvoCota.Grupo, "instagram", 10)];
                c.Status = new(true, 3000, DateTimeOffset.UtcNow.AddSeconds(3000), false, false);
            },
            vm =>
            {
                Assert.DoesNotContain(vm.Cotas.OpcoesAlvo, o =>
                    o.Alvo.Contains("porn", StringComparison.OrdinalIgnoreCase)
                    || o.Rotulo.Contains("porn", StringComparison.OrdinalIgnoreCase));
                return Task.CompletedTask;
            }, aba: 3);
        NenhumBotaoProibido(r, "aba cotas durante bloqueio");
        Assert.Contains("Usar cota", r.Habilitados);
        Assert.Contains("Remover cota", r.Habilitados);
    }

    [Fact]
    public void Demanda2_AbaSessao_MostraCartaoRapidoDeCotas_ESemBotoesProibidos()
    {
        var r = Inspecionar(c =>
            {
                c.RegrasCota = [new(TipoAlvoCota.Grupo, "instagram", 10)];
                c.CotasEmUso.Add("grupo:instagram");
                c.Status = new(true, 3000, DateTimeOffset.UtcNow.AddSeconds(3000), false, false);
            }, aba: 0);
        NenhumBotaoProibido(r, "sessão ativa com cota em uso");
        Assert.Contains(r.Textos, t => t.Contains("Cotas de hoje"));
        Assert.Contains("Bloquear agora", r.Habilitados);
    }
}

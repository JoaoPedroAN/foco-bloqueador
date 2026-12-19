using Foco.Nucleo;
using Foco.Nucleo.Testes.Falsos;

namespace Foco.Nucleo.Testes;

public class ListaCasosCompartilhadosTestes
{
    public static IEnumerable<object?[]> Normalizacao() => CasosLista.NormalizacaoComNulos();
    public static IEnumerable<object?[]> Processos() => CasosLista.Processos();
    public static IEnumerable<object?[]> Pacotes() => CasosLista.Pacotes();
    public static IEnumerable<object[]> Edicao() => CasosLista.NomesEdicao();

    // Tarefa 2: validação de domínio (≥ 10 casos no JSON).
    [Theory, MemberData(nameof(Normalizacao))]
    public void Lista_NormalizaDominios(string entrada, string? esperado) => Assert.Equal(esperado, Dominios.Normalizar(entrada));

    [Fact]
    public void Lista_NormalizaDominios_TemPeloMenos10CasosValidosE10Rejeitados()
    {
        var casos = CasosLista.Raiz().GetProperty("normalizacao").EnumerateArray().ToList();
        Assert.True(casos.Count(c => c.GetProperty("dominio").ValueKind == System.Text.Json.JsonValueKind.String) >= 10);
        Assert.True(casos.Count(c => c.GetProperty("dominio").ValueKind == System.Text.Json.JsonValueKind.Null) >= 10);
    }

    [Fact]
    public void Lista_NormalizaDominios_Nulo() => Assert.Null(Dominios.Normalizar(null));

    [Theory, MemberData(nameof(Processos))]
    public void Lista_NormalizaProcessos(string entrada, string? esperado) =>
        Assert.Equal(esperado, ItemLista.Criar(TipoItem.ProcessoWindows, entrada)?.Valor);

    [Theory, MemberData(nameof(Pacotes))]
    public void Lista_NormalizaPacotes(string entrada, string? esperado) =>
        Assert.Equal(esperado, ItemLista.Criar(TipoItem.PacoteAndroid, entrada)?.Valor);

    // Tarefa 3 e 4: edição com e sem sessão ativa.
    [Theory, MemberData(nameof(Edicao))]
    public void ListaEdicaoCasosCompartilhados(string nome) => CasosLista.ExecutarEdicao(nome);
}

public class ListaPadraoTestes
{
    private static readonly ListaBloqueio Padrao = ListaPadrao.Carregar(dev: false);

    [Fact]
    public void Lista_PadraoContemInstagramYoutube()
    {
        foreach (var d in new[] { "instagram.com", "cdninstagram.com", "threads.net", "youtube.com", "youtu.be", "googlevideo.com", "ytimg.com", "youtubekids.com", "youtube-nocookie.com" })
            Assert.Contains(new ItemLista(TipoItem.Dominio, d), Padrao.ItensAtivos());
        // domínio bloqueia os subdomínios
        Assert.True(Padrao.Bloqueia("www.instagram.com"));
        Assert.True(Padrao.Bloqueia("i.instagram.com"));
        Assert.True(Padrao.Bloqueia("m.youtube.com"));
        Assert.True(Padrao.Bloqueia("WWW.YouTube.com"));
        foreach (var p in new[] { "com.instagram.android", "com.instagram.lite", "com.instagram.barcelona", "com.google.android.youtube", "com.google.android.apps.youtube.music", "com.google.android.apps.youtube.kids", "app.revanced.android.youtube" })
            Assert.True(Padrao.BloqueiaPacote(p), p);
    }

    // Q3: Telegram entra (site, app Android, Telegram Desktop); LinkedIn e WhatsApp ficam de fora.
    [Fact]
    public void Lista_PadraoTemTelegramENaoTemLinkedinNemWhatsapp()
    {
        foreach (var h in new[] { "t.me", "telegram.org", "web.telegram.org", "telegram.me" }) Assert.True(Padrao.Bloqueia(h), h);
        Assert.True(Padrao.BloqueiaPacote("org.telegram.messenger"));
        Assert.True(Padrao.BloqueiaPacote("org.telegram.messenger.web"));
        Assert.True(Padrao.BloqueiaPacote("org.thunderdog.challegram"));
        Assert.True(Padrao.BloqueiaProcesso("Telegram.exe"));
        foreach (var h in new[] { "linkedin.com", "www.linkedin.com", "whatsapp.com", "web.whatsapp.com", "whatsapp.net" }) Assert.False(Padrao.Bloqueia(h), h);
        Assert.False(Padrao.BloqueiaPacote("com.whatsapp"));
        Assert.False(Padrao.BloqueiaPacote("com.linkedin.android"));
    }

    // Q2: YouTube inteiro bloqueado; aulas no Google Drive nunca bloqueadas.
    [Fact]
    public void Lista_NaoBloqueiaDominiosEssenciais()
    {
        foreach (var h in new[] { "drive.google.com", "docs.google.com", "lh3.googleusercontent.com", "googleusercontent.com", "accounts.google.com", "mail.google.com", "gmail.com", "google.com", "www.google.com", "github.com", "claude.ai", "anthropic.com", "pubmed.ncbi.nlm.nih.gov", "ncbi.nlm.nih.gov", "whatsapp.com" })
            Assert.False(Padrao.Bloqueia(h), h);
    }

    [Fact]
    public void Lista_RedesSociaisDoPlano()
    {
        foreach (var d in new[] { "facebook.com", "fb.com", "fbcdn.net", "messenger.com", "tiktok.com", "tiktokcdn.com", "tiktokv.com", "x.com", "twitter.com", "twimg.com", "reddit.com", "redd.it", "redditmedia.com", "pinterest.com", "kwai.com", "snapchat.com", "twitch.tv", "tumblr.com", "9gag.com" })
            Assert.True(Padrao.Bloqueia(d), d);
        foreach (var p in new[] { "com.facebook.katana", "com.facebook.lite", "com.facebook.orca", "com.zhiliaoapp.musically", "com.ss.android.ugc.trill", "com.twitter.android", "com.reddit.frontpage", "com.pinterest", "com.kwai.video", "com.snapchat.android", "tv.twitch.android.app" })
            Assert.True(Padrao.BloqueiaPacote(p), p);
    }

    [Fact]
    public void Lista_BloqueioNaoCasaComParecidos()
    {
        Assert.False(Padrao.Bloqueia("notinstagram.com"));
        Assert.False(Padrao.Bloqueia("instagram.com.exemplo.org"));
        Assert.False(Padrao.Bloqueia("instagram.co"));
        Assert.False(Padrao.Bloqueia(""));
    }

    [Fact]
    public void Lista_Pornografia_CategoriaListaExternaEBuscaSegura()
    {
        var g = Padrao.Grupos.Single(x => x.Id == "pornografia");
        Assert.True(g.Ativo);
        Assert.Contains("pornografia", g.Categorias);
        Assert.Contains("stevenblack-porn", g.ListasExternas);
        Assert.Contains(g.Redirecionamentos, r => r.De == "www.google.com" && r.Para == "forcesafesearch.google.com");
        Assert.Contains(g.Redirecionamentos, r => r.De == "www.bing.com" && r.Para == "strict.bing.com");
        Assert.Empty(g.Dominios); // a lista pornô completa NÃO vai no hosts (PLANO 5)
    }

    [Fact]
    public void Lista_Padrao_EstaNormalizadaSemRepeticaoEValida()
    {
        Assert.Empty(Padrao.Validar());
        var todos = Padrao.Grupos.SelectMany(g => g.Dominios).ToList();
        Assert.Equal(todos.Count, todos.Distinct().Count());
        Assert.All(todos, d => Assert.Equal(d, Dominios.Normalizar(d)));
        Assert.All(Padrao.Grupos, g => Assert.True(g.Ativo)); // padrão: tudo ligado
    }

    [Fact]
    public void Lista_Padrao_FazIdaEVoltaEmJson()
    {
        var volta = ListaBloqueio.DeJson(Padrao.ParaJson());
        Assert.Equal(Padrao.ParaJson(), volta.ParaJson());
        Assert.Equal(Padrao.ItensAtivos().Count, volta.ItensAtivos().Count);
    }

    // Seção 3.3: lista de desenvolvimento só tem domínios de teste.
    [Fact]
    public void Lista_Dev_TemSoDominiosDeTeste()
    {
        var dev = ListaPadrao.Carregar(dev: true);
        Assert.True(dev.Bloqueia("bloqueio-teste.foco.local"));
        Assert.True(dev.Bloqueia("exemplo-bloqueado.foco.local"));
        Assert.False(dev.Bloqueia("instagram.com"));
        Assert.False(dev.Bloqueia("youtube.com"));
        Assert.Empty(dev.Validar());
    }

    [Fact]
    public void Lista_Atual_SegueOBuild() =>
        Assert.Equal(ListaPadrao.Carregar(Limites.EhBuildDev).ParaJson(), ListaPadrao.Atual.ParaJson());

    [Fact]
    public void Lista_ArquivoEmDisco_EhOMesmoQueOEmbutido()
    {
        var disco = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "listas", "padrao.json"));
        Assert.Equal(ListaBloqueio.DeJson(disco).ParaJson(), Padrao.ParaJson());
    }
}

public class ServicoListaTestes
{
    [Theory]
    [InlineData("msedge.exe")]
    [InlineData("wwahost.exe")]
    [InlineData("msedgewebview2.exe")]
    [InlineData("explorer.exe")]
    public void Lista_RecusaProcessoProtegidoNasDuasOperacoes(string nome)
    {
        var (sessao, servico) = SessaoDeTrintaMinutos();
        var atual = ListaPadrao.Carregar(false);
        var item = ItemLista.Criar(TipoItem.ProcessoWindows, nome)!;
        foreach (var s in new Sessao?[] { null, sessao })
        {
            Assert.False(servico.Adicionar(atual, item, s).Aceita);
            Assert.False(servico.Salvar(atual, atual.ComItem(item), s).Aceita);
        }
    }

    private static (Sessao sessao, ServicoLista servico) SessaoDeTrintaMinutos()
    {
        var inicio = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        var r = new Relogios(new MonotonicoFalso(TimeSpan.FromHours(1)), new SistemaFalso { AgoraUtc = inicio }, new RedeFalsa { Hora = inicio });
        var fuso = TimeZoneInfo.CreateCustomTimeZone("teste", TimeSpan.FromHours(-3), "teste", "teste");
        return (Sessao.Iniciar(TimeSpan.FromMinutes(30), r, Limites.Producao).Sessao!, new ServicoLista(fuso));
    }

    [Fact]
    public void Lista_RecusaRemocaoComSessaoAtiva()
    {
        var (sessao, servico) = SessaoDeTrintaMinutos();
        var padrao = ListaPadrao.Carregar(dev: false);
        var semInstagram = ListaBloqueio.DeJson(padrao.ParaJson()).SemDominio("instagram.com");
        var r = servico.Salvar(padrao, semInstagram, sessao);
        Assert.False(r.Aceita);
        Assert.Equal("Remoção travada até 07:30", r.Mensagem);
        Assert.Contains(new ItemLista(TipoItem.Dominio, "instagram.com"), r.Recusados);
        Assert.True(r.Lista.Bloqueia("instagram.com")); // lista anterior intacta
    }

    [Fact]
    public void Lista_RecusaDesligarGrupoComSessaoAtiva()
    {
        var (sessao, servico) = SessaoDeTrintaMinutos();
        var padrao = ListaPadrao.Carregar(dev: false);
        var r = servico.Salvar(padrao, padrao.ComGrupoAtivo("youtube", false), sessao);
        Assert.False(r.Aceita);
        Assert.True(r.Lista.Bloqueia("youtube.com"));
    }

    [Fact]
    public void Lista_AceitaAdicaoComSessaoAtiva()
    {
        var (sessao, servico) = SessaoDeTrintaMinutos();
        var padrao = ListaPadrao.Carregar(dev: false);
        Assert.False(padrao.Bloqueia("exemplo-novo.com"));
        var r = servico.Adicionar(padrao, ItemLista.Criar(TipoItem.Dominio, "https://www.exemplo-novo.com/")!, sessao);
        Assert.True(r.Aceita);
        Assert.True(r.Lista.Bloqueia("exemplo-novo.com")); // vale na hora
        Assert.True(r.Lista.Bloqueia("www.exemplo-novo.com"));
        Assert.True(r.Lista.Bloqueia("instagram.com")); // o resto continua
    }

    [Fact]
    public void Lista_SemSessao_PermiteTudo()
    {
        var servico = new ServicoLista();
        var padrao = ListaPadrao.Carregar(dev: false);
        var r = servico.Salvar(padrao, padrao.SemDominio("instagram.com").ComGrupoAtivo("youtube", false), null);
        Assert.True(r.Aceita);
        Assert.False(r.Lista.Bloqueia("instagram.com"));
        Assert.False(r.Lista.Bloqueia("youtube.com"));
    }

    [Fact]
    public void Lista_Adicionar_NaoAlteraAListaOriginal()
    {
        var padrao = ListaPadrao.Carregar(dev: false);
        var antes = padrao.ParaJson();
        new ServicoLista().Adicionar(padrao, ItemLista.Criar(TipoItem.Dominio, "novo-site.com")!, null);
        Assert.Equal(antes, padrao.ParaJson());
    }

    // Revisão W02 r1, correção 1: as proteções do grupo Pornografia (categoria, lista externa, busca segura)
    // também são "itens ativos" e não podem ser removidas com a sessão ativa.
    [Fact]
    public void Lista_RecusaDesligarOuApagarPornografiaComSessaoAtiva()
    {
        var (sessao, servico) = SessaoDeTrintaMinutos();
        var padrao = ListaPadrao.Carregar(dev: false);
        var desligada = servico.Salvar(padrao, padrao.ComGrupoAtivo("pornografia", false), sessao);
        Assert.False(desligada.Aceita);
        Assert.Equal("Remoção travada até 07:30", desligada.Mensagem);
        Assert.Contains(new ItemLista(TipoItem.Categoria, "pornografia"), desligada.Recusados);
        Assert.Contains(new ItemLista(TipoItem.ListaExterna, "stevenblack-porn"), desligada.Recusados);
        Assert.Contains(new ItemLista(TipoItem.Redirecionamento, "www.google.com=>forcesafesearch.google.com"), desligada.Recusados);

        var apagada = ListaBloqueio.DeJson(padrao.ParaJson());
        var semPorno = new ListaBloqueio { Versao = apagada.Versao, Grupos = [.. apagada.Grupos.Where(g => g.Id != "pornografia")] };
        Assert.False(servico.Salvar(padrao, semPorno, sessao).Aceita);
    }

    [Fact]
    public void Lista_SemSessao_PermiteDesligarPornografia()
    {
        var padrao = ListaPadrao.Carregar(dev: false);
        var r = new ServicoLista().Salvar(padrao, padrao.ComGrupoAtivo("pornografia", false), null);
        Assert.True(r.Aceita);
        Assert.DoesNotContain(new ItemLista(TipoItem.Categoria, "pornografia"), r.Lista.ItensAtivos());
    }

    // Sugestão do revisor: Adicionar também valida (um ItemLista montado na marra não passa).
    [Fact]
    public void Lista_Adicionar_RecusaItemNaoNormalizado()
    {
        var padrao = ListaPadrao.Carregar(dev: false);
        var r = new ServicoLista().Adicionar(padrao, new ItemLista(TipoItem.Dominio, "HTTP://X.com"), null);
        Assert.False(r.Aceita);
        Assert.Equal(padrao.ParaJson(), r.Lista.ParaJson());
    }
}

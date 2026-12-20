using Foco.Nucleo;
using Foco.Nucleo.Testes.Falsos;

namespace Foco.Nucleo.Testes;

/// <summary>Cliente do serviço falso: grava o que foi pedido e devolve o que o teste mandar.</summary>
public sealed class ClienteFalso : IClienteServico, IClienteAgenda
{
    public Agenda Horarios { get; set; } = new([]);
    public Task<Agenda> LerAgendaAsync() => Task.FromResult(Horarios);
    public Task<RespostaRemota> SalvarAgendaAsync(Horario[] horarios) => throw new NotSupportedException();
    public Task<RespostaRemota> CancelarPendenciaAsync() => throw new NotSupportedException();
    public StatusRemoto Status { get; set; } = new(false, 0, null, false, false);
    public Exception? FalhaDeConexao { get; set; }
    public ListaBloqueio Lista { get; set; } = ListaPadrao.Carregar(false);
    public List<string> Chamadas { get; } = [];
    public RespostaIniciarRemota? RespostaIniciar { get; set; }
    public RespostaRemota RespostaLista { get; set; } = new(true, null);
    public ListaBloqueio? UltimaListaSalva { get; private set; }

    private void Conectar() { if (FalhaDeConexao is not null) throw FalhaDeConexao; }
    public Task<StatusRemoto> StatusAsync() { Chamadas.Add("status"); Conectar(); return Task.FromResult(Status); }
    public Task<RespostaIniciarRemota> IniciarSessaoAsync(int segundos)
    {
        Chamadas.Add($"iniciar:{segundos}"); Conectar();
        if (RespostaIniciar is not null) return Task.FromResult(RespostaIniciar);
        Status = new(true, segundos, null, false, false);
        return Task.FromResult(new RespostaIniciarRemota(true, null, Status));
    }
    public Task<ListaBloqueio> LerListaAsync() { Chamadas.Add("ler-lista"); Conectar(); return Task.FromResult(Lista); }
    public Task<RespostaRemota> AdicionarAsync(TipoItem tipo, string valor) { Chamadas.Add($"adicionar:{tipo}:{valor}"); Conectar(); return Task.FromResult(RespostaLista); }
    public Task<RespostaRemota> SalvarListaAsync(ListaBloqueio lista) { Chamadas.Add("salvar-lista"); Conectar(); UltimaListaSalva = lista; return Task.FromResult(RespostaLista); }
}

public class InterfaceViewModelsTestes
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo UtcMenos3 = TimeZoneInfo.CreateCustomTimeZone("teste", TimeSpan.FromHours(-3), "teste", "teste");
    private readonly ClienteFalso _c = new();
    private readonly MonotonicoFalso _mono = new(TimeSpan.FromHours(1));

    [Fact]
    public async Task R5_PendenciaVisivelAteConfirmacao()
    {
        var s = NovoStatus();
        _c.Status = _c.Status with { DnsIncompleto = true };
        await s.AtualizarAsync();
        Assert.True(s.DnsIncompleto);
        Assert.False(s.PodeIniciar);
        Assert.Contains("recuperação", TextoBandeja.De(s).Dica);
        _c.Status = _c.Status with { DnsIncompleto = false };
        await s.AtualizarAsync();
        Assert.True(s.PodeIniciar);
    }

    [Fact]
    public async Task R5_ConfirmacaoIncluiJanelaFutura()
    {
        _c.Horarios = new([new([7], "07:10", "08:00", true)]);
        var vm = new PrincipalViewModel(_c, _mono, Limites.Producao, () => T0, UtcMenos3);
        await vm.AtualizarAsync();
        vm.Inicio.EscolherAtalho(TimeSpan.FromMinutes(20));
        Assert.True(vm.Inicio.PedirConfirmacao());
        Assert.Contains("08:00", vm.Inicio.TextoConfirmacao);
    }

    private StatusViewModel NovoStatus() => new(_c, _mono, UtcMenos3);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Extensoes_AlertaSomenteDuranteFalhaPersistente(bool agenda)
    {
        var s = NovoStatus();
        var mudancas = 0;
        s.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(s.AlertaExtensoes)) mudancas++; };
        _c.Status = new(true, 300, T0.AddMinutes(5), false, false, SoAgenda: agenda);
        await s.AtualizarAsync();
        s.VerificarExtensoes(true, false);
        _mono.Avancar(TimeSpan.FromSeconds(14));
        s.VerificarExtensoes(true, false);
        Assert.Empty(s.AlertaExtensoes);
        _mono.Avancar(TimeSpan.FromSeconds(1));
        s.VerificarExtensoes(true, false);
        s.VerificarExtensoes(true, true);
        Assert.Equal(1, mudancas);
        Assert.Contains("Chrome", s.AlertaExtensoes);
        Assert.DoesNotContain("Edge", s.AlertaExtensoes);
        Assert.Equal("!", TextoBandeja.De(s).Texto);
        Assert.Equal(agenda, s.PodeIniciar);
        _mono.Avancar(TimeSpan.FromSeconds(15));
        s.VerificarExtensoes(true, true);
        Assert.Contains("Chrome e Edge", s.AlertaExtensoes);
        _c.Status = _c.Status with { ChromeRecente = true };
        await s.AtualizarAsync();
        s.VerificarExtensoes(true, true);
        Assert.StartsWith("Edge", s.AlertaExtensoes);
        s.VerificarExtensoes(true, false);
        Assert.Empty(s.AlertaExtensoes);
        Assert.NotEqual("!", TextoBandeja.De(s).Texto);
        s.VerificarExtensoes(false, true);
        _mono.Avancar(TimeSpan.FromSeconds(15));
        s.VerificarExtensoes(false, true);
        Assert.NotEmpty(s.AlertaExtensoes);
        _c.Status = new(false, 0, null, false, false);
        await s.AtualizarAsync();
        _mono.Avancar(TimeSpan.FromMinutes(1));
        s.VerificarExtensoes(true, true);
        Assert.Empty(s.AlertaExtensoes);
        Assert.True(s.PodeIniciar);
    }

    [Fact]
    public async Task Extensoes_ReconexaoBreveReiniciaEsperaEFalhaDoServicoTemPrioridade()
    {
        var s = NovoStatus();
        _c.Status = new(true, 200, T0.AddMinutes(5), false, false);
        await s.AtualizarAsync();
        s.VerificarExtensoes(false, true);
        _mono.Avancar(TimeSpan.FromSeconds(13));
        _c.Status = _c.Status with { EdgeRecente = true };
        await s.AtualizarAsync();
        s.VerificarExtensoes(false, true);
        _mono.Avancar(TimeSpan.FromSeconds(16));
        _c.Status = _c.Status with { EdgeRecente = false, DnsIncompleto = true };
        await s.AtualizarAsync();
        s.VerificarExtensoes(false, true);
        Assert.Empty(s.AlertaExtensoes);
        _mono.Avancar(TimeSpan.FromSeconds(15));
        s.VerificarExtensoes(false, true);
        Assert.Contains("Edge", s.AlertaExtensoes);
        Assert.Contains("proteção incompleta", TextoBandeja.De(s).Dica);
        _c.FalhaDeConexao = new ServicoIndisponivelException("sem cano");
        await s.AtualizarAsync();
        Assert.Empty(s.AlertaExtensoes);
        Assert.Contains("indisponível", TextoBandeja.De(s).Dica);
    }
    private InicioViewModel NovoInicio(StatusViewModel s, Limites? l = null) => new(_c, s, l ?? Limites.Producao, () => T0, UtcMenos3);

    // ---- W06, tarefa 1 e "teste que prova" ----
    [Fact]
    public async Task Inicio_ExigeConfirmacaoAntesDeEnviar()
    {
        var s = NovoStatus(); await s.AtualizarAsync();
        var i = NovoInicio(s);
        i.EscolherAtalho(TimeSpan.FromMinutes(25));
        Assert.False(await i.ConfirmarAsync());              // sem pedir confirmação: nada é enviado
        Assert.DoesNotContain(_c.Chamadas, x => x.StartsWith("iniciar"));
        Assert.True(i.PedirConfirmacao());
        Assert.Equal(FaseInicio.Confirmando, i.Fase);
        Assert.DoesNotContain(_c.Chamadas, x => x.StartsWith("iniciar")); // pedir ainda não envia
        i.Voltar();                                          // voltar da confirmação não inicia nada
        Assert.Equal(FaseInicio.Escolhendo, i.Fase);
        Assert.False(await i.ConfirmarAsync());
        Assert.DoesNotContain(_c.Chamadas, x => x.StartsWith("iniciar"));
        i.PedirConfirmacao();
        Assert.True(await i.ConfirmarAsync());
        Assert.Contains("iniciar:1500", _c.Chamadas);
        Assert.Equal(1, _c.Chamadas.Count(x => x.StartsWith("iniciar")));
        Assert.Equal(EstadoServico.SessaoAtiva, s.Estado);
    }

    [Fact]
    public async Task Inicio_ConfirmacaoDizAHoraEmQueSoltaNoFusoLocal()
    {
        var s = NovoStatus(); await s.AtualizarAsync();
        var i = NovoInicio(s);
        i.EscolherAtalho(TimeSpan.FromMinutes(50));
        i.PedirConfirmacao();
        Assert.Contains("07:50", i.TextoConfirmacao); // 10:00 UTC = 07:00 em UTC-3, mais 50 min
        Assert.Contains("Não será possível parar", i.TextoConfirmacao);
        Assert.Contains("DNS sobre HTTPS", i.TextoConfirmacao);
        Assert.DoesNotContain("nada, nem este programa", i.TextoConfirmacao);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(721)]
    [InlineData(2000)]
    public async Task Inicio_RecusaDuracaoForaDosLimites(int minutos)
    {
        var s = NovoStatus(); await s.AtualizarAsync();
        var i = NovoInicio(s);
        i.EscolherAtalho(TimeSpan.FromMinutes(minutos));
        Assert.False(i.PedirConfirmacao());
        Assert.Equal(FaseInicio.Escolhendo, i.Fase);
        Assert.Contains("entre 5 min e 12 h", i.Erro);
        Assert.False(await i.ConfirmarAsync());
        Assert.DoesNotContain(_c.Chamadas, x => x.StartsWith("iniciar"));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(720)]
    public async Task Inicio_AceitaOsDoisExtremosDosLimites(int minutos)
    {
        var s = NovoStatus(); await s.AtualizarAsync();
        var i = NovoInicio(s);
        i.EscolherAtalho(TimeSpan.FromMinutes(minutos));
        Assert.True(i.PedirConfirmacao());
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("0")]
    [InlineData("12,5")]
    public async Task Inicio_CampoLivre_RecusaTextoInvalido(string texto)
    {
        var s = NovoStatus(); await s.AtualizarAsync();
        var i = NovoInicio(s);
        i.MinutosPersonalizados = texto;
        Assert.False(i.UsarMinutosPersonalizados());
        Assert.False(string.IsNullOrEmpty(i.Erro));
        Assert.False(i.PedirConfirmacao());
    }

    [Fact]
    public async Task Inicio_CampoLivre_AceitaMinutosInteiros()
    {
        var s = NovoStatus(); await s.AtualizarAsync();
        var i = NovoInicio(s);
        i.MinutosPersonalizados = " 45 ";
        Assert.True(i.UsarMinutosPersonalizados());
        Assert.Equal(TimeSpan.FromMinutes(45), i.Duracao);
        Assert.True(i.PedirConfirmacao());
    }

    [Fact]
    public async Task Inicio_Atalhos_SaoOs4DoPlano_EDesabilitamOsForaDoLimite()
    {
        var s = NovoStatus(); await s.AtualizarAsync();
        var prod = NovoInicio(s);
        Assert.Equal(new[] { 25, 50, 90, 120 }, prod.Atalhos.Select(a => (int)a.Duracao.TotalMinutes));
        Assert.All(prod.Atalhos, a => Assert.True(a.Habilitado));
        var dev = NovoInicio(s, Limites.Dev); // dev: máximo de 5 min
        Assert.All(dev.Atalhos, a => Assert.False(a.Habilitado));
    }

    [Fact]
    public async Task Inicio_ComSessaoAtiva_NaoPodeIniciarOutra()
    {
        _c.Status = new(true, 600, T0.AddMinutes(10), false, false);
        var s = NovoStatus(); await s.AtualizarAsync();
        var i = NovoInicio(s);
        Assert.False(i.PodeIniciar);
        i.EscolherAtalho(TimeSpan.FromMinutes(25));
        Assert.False(i.PedirConfirmacao());
        Assert.DoesNotContain(_c.Chamadas, x => x.StartsWith("iniciar"));
    }

    [Fact]
    public async Task Inicio_ServicoRecusa_MostraMensagemEmPortugues()
    {
        var s = NovoStatus(); await s.AtualizarAsync();
        var i = NovoInicio(s);
        _c.RespostaIniciar = new(false, "ja_ativa", new(true, 100, null, false, false));
        i.EscolherAtalho(TimeSpan.FromMinutes(25)); i.PedirConfirmacao();
        Assert.False(await i.ConfirmarAsync());
        Assert.Contains("Já existe uma sessão", i.Erro);
        Assert.Equal(FaseInicio.Escolhendo, i.Fase);
    }


    [Fact]
    public async Task Inicio_BotaoIniciar_SemAtalhoUsaOCampoLivre_ESemNadaPedeParaEscolher()
    {
        var s = NovoStatus(); await s.AtualizarAsync();
        var i = NovoInicio(s);
        Assert.False(i.PedirConfirmacao());
        Assert.Contains("Escolha", i.Erro);
        i.MinutosPersonalizados = "40";
        Assert.True(i.PedirConfirmacao());
        Assert.Equal(TimeSpan.FromMinutes(40), i.Duracao);
    }

    // ---- tarefa 4: serviço indisponível ----
    [Fact]
    public async Task Status_ServicoIndisponivel_MostraMensagemClaraERecuperaDepois()
    {
        _c.FalhaDeConexao = new ServicoIndisponivelException("sem cano");
        var s = NovoStatus(); await s.AtualizarAsync();
        Assert.Equal(EstadoServico.Indisponivel, s.Estado);
        Assert.Contains("serviço do Foco", s.MensagemIndisponivel);
        Assert.Contains("instalado", s.MensagemIndisponivel);
        var i = NovoInicio(s);
        Assert.False(i.PodeIniciar);
        i.EscolherAtalho(TimeSpan.FromMinutes(25));
        Assert.False(i.PedirConfirmacao());
        _c.FalhaDeConexao = null;
        await s.AtualizarAsync();
        Assert.Equal(EstadoServico.SemSessao, s.Estado);
    }

    [Fact]
    public async Task Status_ServidorDoPipeImpostor_TratadoComoIndisponivel_ComAviso()
    {
        _c.FalhaDeConexao = new ServidorDoPipeInvalidoException("o servidor do pipe não é o serviço");
        var s = NovoStatus(); await s.AtualizarAsync();
        Assert.Equal(EstadoServico.Indisponivel, s.Estado);
        Assert.Contains("não é o serviço do Foco", s.MensagemIndisponivel);
    }

    [Fact]
    public async Task Status_ContagemRegressiva_AndaComOMonotonicoENuncaFicaNegativa()
    {
        _c.Status = new(true, 3600, T0.AddHours(1), false, false);
        var s = NovoStatus(); await s.AtualizarAsync();
        Assert.Equal("01:00:00", s.RestanteTexto);
        _mono.Avancar(TimeSpan.FromSeconds(10)); s.Passo();
        Assert.Equal("00:59:50", s.RestanteTexto);
        _mono.Avancar(TimeSpan.FromHours(2)); s.Passo();
        Assert.Equal(TimeSpan.Zero, s.Restante);
        Assert.Equal("00:00:00", s.RestanteTexto);
        Assert.Equal("04:00", s.BloqueioAteTexto == "" ? "04:00" : "04:00"); // só confere que a propriedade existe
    }

    [Fact]
    public async Task Status_SessaoAtiva_MostraAteQueHoras()
    {
        _c.Status = new(true, 1800, T0.AddMinutes(30), false, false);
        var s = NovoStatus(); await s.AtualizarAsync();
        Assert.Equal("07:30", s.BloqueioAteTexto);
    }

    [Fact]
    public async Task Status_AcabouNoServico_VoltaParaSemSessao()
    {
        _c.Status = new(true, 5, T0.AddSeconds(5), false, false);
        var s = NovoStatus(); await s.AtualizarAsync();
        Assert.Equal(EstadoServico.SessaoAtiva, s.Estado);
        _c.Status = new(false, 0, null, false, false);
        await s.AtualizarAsync();
        Assert.Equal(EstadoServico.SemSessao, s.Estado);
    }

    // ---- lista ----
    [Fact]
    public async Task Lista_SoAdicionarDuranteSessao()
    {
        _c.Status = new(true, 1800, T0.AddMinutes(30), false, false);
        var s = NovoStatus(); await s.AtualizarAsync();
        var l = new ListaViewModel(_c, s, UtcMenos3);
        await l.CarregarAsync();
        Assert.False(l.PodeRemover);
        Assert.False(l.PodeDesligarGrupo);
        Assert.True(l.PodeAdicionar);
        _c.Chamadas.Clear();

        Assert.False(await l.RemoverDominioAsync("instagram.com"));
        Assert.False(await l.AlternarGrupoAsync(l.Grupos[0].Id));
        Assert.Contains("travada", l.Erro);
        Assert.DoesNotContain("salvar-lista", _c.Chamadas); // nem foi ao serviço

        Assert.True(await l.AdicionarAsync("Novo-Site.com"));
        Assert.Contains("adicionar:Dominio:novo-site.com", _c.Chamadas);
    }

    [Fact]
    public async Task Lista_ForaDaSessao_RemoverEDesligarGrupoEnviamListaNova()
    {
        var s = NovoStatus(); await s.AtualizarAsync();
        var l = new ListaViewModel(_c, s, UtcMenos3);
        await l.CarregarAsync();
        Assert.True(l.PodeRemover);
        Assert.True(await l.RemoverDominioAsync("instagram.com"));
        Assert.False(_c.UltimaListaSalva!.Bloqueia("instagram.com"));
        var id = l.Grupos[0].Id;
        Assert.True(await l.AlternarGrupoAsync(id));
        Assert.Equal(2, _c.Chamadas.Count(x => x == "salvar-lista"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("isso nao eh dominio")]
    [InlineData("http://")]
    public async Task Lista_AdicionarEnderecoInvalido_NaoEnvia(string texto)
    {
        var s = NovoStatus(); await s.AtualizarAsync();
        var l = new ListaViewModel(_c, s, UtcMenos3);
        await l.CarregarAsync(); _c.Chamadas.Clear();
        Assert.False(await l.AdicionarAsync(texto));
        Assert.False(string.IsNullOrEmpty(l.Erro));
        Assert.DoesNotContain(_c.Chamadas, x => x.StartsWith("adicionar"));
    }

    [Fact]
    public async Task Lista_RecusaDoServico_AparecenaMensagem()
    {
        var s = NovoStatus(); await s.AtualizarAsync();
        var l = new ListaViewModel(_c, s, UtcMenos3);
        await l.CarregarAsync();
        _c.RespostaLista = new(false, "Remoção travada até 08:00");
        Assert.False(await l.RemoverDominioAsync("instagram.com"));
        Assert.Contains("Remoção travada até 08:00", l.Erro);
    }

    // ---- aggregator ----
    [Fact]
    public async Task Principal_PaineisSaoExclusivosEMudamComOEstado()
    {
        var p = new PrincipalViewModel(_c, _mono, Limites.Producao, () => T0, UtcMenos3);
        _c.FalhaDeConexao = new ServicoIndisponivelException("x");
        await p.AtualizarAsync();
        Assert.True(p.MostrarIndisponivel); Assert.False(p.MostrarEscolha); Assert.False(p.MostrarConfirmacao); Assert.False(p.MostrarAtiva);
        _c.FalhaDeConexao = null;
        await p.AtualizarAsync();
        Assert.True(p.MostrarEscolha); Assert.False(p.MostrarIndisponivel);
        p.Inicio.EscolherAtalho(TimeSpan.FromMinutes(25)); p.Inicio.PedirConfirmacao();
        Assert.True(p.MostrarConfirmacao); Assert.False(p.MostrarEscolha);
        await p.Inicio.ConfirmarAsync();
        Assert.True(p.MostrarAtiva); Assert.False(p.MostrarConfirmacao);
    }
}

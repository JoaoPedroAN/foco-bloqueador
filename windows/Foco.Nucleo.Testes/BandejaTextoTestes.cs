using Foco.Nucleo.Testes.Falsos;

namespace Foco.Nucleo.Testes;

/// <summary>W06 rodada 2: o texto do ícone da bandeja e a dica são uma regra pura, testada sem janela.</summary>
public class BandejaTextoTestes
{
    private static async Task<StatusViewModel> Status(Action<ClienteFalso> preparar)
    {
        var cliente = new ClienteFalso(); preparar(cliente);
        var vm = new StatusViewModel(cliente, new MonotonicoFalso(TimeSpan.Zero), TimeZoneInfo.Utc);
        await vm.AtualizarAsync();
        return vm;
    }

    private static StatusRemoto Ativa(TimeSpan resta) => new(true, resta.TotalSeconds, new DateTimeOffset(2026, 12, 17, 15, 0, 0, TimeSpan.Zero) + resta, false, false);

    [Fact]
    public async Task Bandeja_SessaoDe45Min_MostraMinutosEContagemNaDica()
    {
        var vm = await Status(c => c.Status = Ativa(TimeSpan.FromMinutes(45)));
        var b = TextoBandeja.De(vm);
        Assert.Equal("45", b.Texto);
        Assert.Equal("Foco: faltam 00:45:00 (até 15:45)", b.Dica);
        Assert.True(b.SessaoAtiva);
    }

    [Fact]
    public async Task Bandeja_MinutosArredondamParaCima()
    {
        var vm = await Status(c => c.Status = Ativa(TimeSpan.FromSeconds(44 * 60 + 1)));
        Assert.Equal("45", TextoBandeja.De(vm).Texto);
    }

    [Theory]
    [InlineData(100, "1h")]
    [InlineData(185, "3h")]
    [InlineData(720, "12h")]
    public async Task Bandeja_CemMinutosOuMais_MostraHoras(int minutos, string esperado)
    {
        var vm = await Status(c => c.Status = Ativa(TimeSpan.FromMinutes(minutos)));
        Assert.Equal(esperado, TextoBandeja.De(vm).Texto);
    }

    [Fact]
    public async Task Bandeja_NoveNoveMinutos_AindaMostraMinutos()
    {
        var vm = await Status(c => c.Status = Ativa(TimeSpan.FromMinutes(99)));
        Assert.Equal("99", TextoBandeja.De(vm).Texto);
    }

    [Fact]
    public async Task Bandeja_ServicoIndisponivel_MostraExclamacao()
    {
        var vm = await Status(c => c.FalhaDeConexao = new ServicoIndisponivelException("x"));
        var b = TextoBandeja.De(vm);
        Assert.Equal("!", b.Texto);
        Assert.Equal("Foco: serviço indisponível", b.Dica);
        Assert.False(b.SessaoAtiva);
    }

    [Fact]
    public async Task Bandeja_SemSessao_MostraF()
    {
        var vm = await Status(_ => { });
        var b = TextoBandeja.De(vm);
        Assert.Equal("F", b.Texto);
        Assert.Equal("Foco: sem sessão", b.Dica);
    }

    [Fact]
    public void Bandeja_AindaConectando_MostraF()
    {
        var vm = new StatusViewModel(new ClienteFalso(), new MonotonicoFalso(TimeSpan.Zero), TimeZoneInfo.Utc);
        Assert.Equal("F", TextoBandeja.De(vm).Texto);
    }

    [Fact]
    public async Task Bandeja_DicaNuncaPassaDe63Caracteres()
    {
        var vm = await Status(c => c.Status = Ativa(TimeSpan.FromHours(12)));
        Assert.True(TextoBandeja.De(vm).Dica.Length <= 63);
    }

    [Fact]
    public void Bandeja_MenuNaoTemOpcaoDeParar()
    {
        var proibido = new System.Text.RegularExpressions.Regex(@"parar|cancelar|encerrar|desistir|interromper|finalizar|stop|sair da sess", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Assert.NotEmpty(TextoBandeja.ItensDoMenu);
        foreach (var item in TextoBandeja.ItensDoMenu)
            Assert.False(proibido.IsMatch(item), $"item de menu proibido: {item}");
        Assert.Contains(TextoBandeja.ItensDoMenu, i => i.Contains("o bloqueio continua"));
    }
}

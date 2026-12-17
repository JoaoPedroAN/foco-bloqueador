using Foco.Nucleo;

namespace Foco.Nucleo.Testes;

public class RepositorioSessaoTestes : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "foco-testes-" + Guid.NewGuid().ToString("N"));
    public RepositorioSessaoTestes() => Directory.CreateDirectory(_pasta);
    public void Dispose() { try { Directory.Delete(_pasta, true); } catch { /* limpeza do temporário */ } }

    private static EstadoSessao Estado(int minutos) => new(
        InicioUtc: new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero),
        FimUtc: new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero).AddMinutes(minutos),
        DuracaoSegundos: minutos * 60L,
        UltimoHorarioUtc: new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void SalvarECarregar_Funciona()
    {
        var repo = new RepositorioSessao(Path.Combine(_pasta, "sessao.json"));
        Assert.Null(repo.Carregar());
        repo.Salvar(Estado(30));
        Assert.Equal(Estado(30), repo.Carregar());
    }

    // Tarefa 3 do W01: queda no meio da gravação mantém o arquivo anterior válido.
    [Fact]
    public void QuedaNoMeioDaGravacao_MantemArquivoAnteriorValido()
    {
        var caminho = Path.Combine(_pasta, "sessao.json");
        new RepositorioSessao(caminho).Salvar(Estado(30));

        var quedaNoMeio = new RepositorioSessao(caminho, aoMeioDaGravacao: () => throw new IOException("queda de energia simulada"));
        Assert.Throws<IOException>(() => quedaNoMeio.Salvar(Estado(60)));

        Assert.Equal(Estado(30), new RepositorioSessao(caminho).Carregar()); // continua o anterior, íntegro
        // e uma gravação normal depois da queda funciona e sobrescreve o temporário abandonado
        new RepositorioSessao(caminho).Salvar(Estado(90));
        Assert.Equal(Estado(90), new RepositorioSessao(caminho).Carregar());
    }

    [Fact]
    public void ArquivoCorrompido_NaoLiberaASessaoEmSilencio()
    {
        var caminho = Path.Combine(_pasta, "sessao.json");
        File.WriteAllText(caminho, "{ isto nao é json");
        Assert.Throws<SessaoCorrompidaException>(() => new RepositorioSessao(caminho).Carregar());
    }

    // Sugestão do revisor: JSON válido mas vazio/sem campos não pode virar "sessão encerrada" (soltaria o bloqueio).
    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("{\"DuracaoSegundos\":0}")]
    public void JsonValidoSemCampos_LancaCorrompida(string conteudo)
    {
        var caminho = Path.Combine(_pasta, "sessao.json");
        File.WriteAllText(caminho, conteudo);
        Assert.Throws<SessaoCorrompidaException>(() => new RepositorioSessao(caminho).Carregar());
    }
}

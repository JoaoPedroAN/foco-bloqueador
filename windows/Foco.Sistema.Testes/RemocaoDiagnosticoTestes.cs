using static Foco.Sistema.Testes.PoliticasSistemaTestes;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

[Collection("Sistema")]
public class RemocaoDiagnosticoTestes
{
    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public async Task W10_CancelamentoAntesDeRemover()
    {
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        var fase = Environment.GetEnvironmentVariable("FASE")!;
        Assert.Contains(fase, new[] { "controle", "status", "originais", "parada", "aguardar", "excluir", "conferir", "ausente" });
        var pasta = PastaEvidencias!;
        var log = Path.Combine(pasta, "remocao-dev.log");
        var prova = Path.Combine(pasta, "cancelamento.log");
        var fixture = new ServicoFixture();
        Assert.True(fixture.Instalado);
        var consulta = $"query {ServicoFixture.Nome}";
        try
        {
            await using (var chrome = await CdpSessao.IniciarAsync(Chrome()))
            {
                await fixture.GarantirSessao();
                using var limite = new CancellationTokenSource(500);
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    chrome.EnviarAsync("Runtime.evaluate", new
                    {
                        expression = "new Promise(resolve => setTimeout(resolve, 30000))",
                        awaitPromise = true
                    }, limite.Token));
                Assert.True(limite.IsCancellationRequested);
                File.WriteAllText(prova, $"Comunicação cancelada com sessão ativa. Cenário {fase}.\n");
            }

            if (fase != "controle")
            {
                // Apenas a cópia de teste é interrompida. Não há opção de injeção no pacote.
                var dir = Directory.CreateTempSubdirectory("foco-ensaio-").FullName;
                var origem = Path.Combine(RaizDoRepositorio(), "ferramentas");
                File.Copy(Path.Combine(origem, "pipe-dev.ps1"), Path.Combine(dir, "pipe-dev.ps1"));
                File.Copy(Path.Combine(origem, "recuperacao.lib.ps1"), Path.Combine(dir, "recuperacao.lib.ps1"));
                var script = Path.Combine(dir, "interrompido.ps1");
                var texto = File.ReadAllText(Path.Combine(origem, "instalar-servico.ps1"));
                const string linha = "[Console]::WriteLine(\"FOCO_ETAPA=$Etapa $($tempo.ElapsedMilliseconds)ms\")";
                Assert.Contains(linha, texto);
                File.WriteAllText(script, texto.Replace(linha, linha + $"\n    if ($Etapa -eq '{fase}') {{ exit 81 }}"));
                var erro = Assert.Throws<InvalidOperationException>(() => fixture.Remover(script));
                Assert.Contains("(81)", erro.Message);
                Assert.Contains($"ultima={fase} saida=81 codigo=81", File.ReadAllText(log));
                Assert.True(File.Exists(Path.Combine(pasta, "fixture-antes-emergencia.log")));
                Assert.Contains("HostsOriginal=True", File.ReadAllText(Path.Combine(pasta, "fixture-falha.log")));
                var ausente = fase is "conferir" or "ausente";
                Assert.Equal(ausente ? 1060 : 0, Executar("sc.exe", consulta).Codigo);
                File.AppendAllText(prova, $"Falha induzida detectada. Serviço ausente={ausente}.\n");
            }
        }
        finally
        {
            // Restabelecer a condição normal do laboratório para usar o auxiliar original.
            var codigo = Executar("sc.exe", consulta).Codigo;
            if (codigo == 0)
            {
                if (fase is "aguardar" or "excluir")
                {
                    Assert.True(EsperarAte(() => fixture.Estado() == "STOPPED", TimeSpan.FromSeconds(20)));
                    Assert.Equal(0, Executar("sc.exe", $"start {ServicoFixture.Nome}").Codigo);
                    Assert.True(EsperarAte(() => fixture.Estado() == "RUNNING", TimeSpan.FromSeconds(20)));
                }
                fixture.Dispose();
            }
            else Assert.Equal(1060, codigo);
        }
        Assert.Equal(1060, Executar("sc.exe", consulta).Codigo);
        Assert.Equal(fixture.HashOriginal, HashHosts());
        if (fase is not ("conferir" or "ausente"))
            Assert.Contains("ultima=ausente saida=0 codigo=0", File.ReadAllText(log));
        File.AppendAllText(prova, "Conferência final independente 1060 e hosts idêntico.\n");
    }
}

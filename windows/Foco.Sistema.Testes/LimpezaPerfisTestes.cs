namespace Foco.Sistema.Testes;

public class LimpezaPerfisTestes
{
    [Xunit.Fact]
    public async Task ArquivoEmUsoNaPrimeiraTentativa_ExcluiQuandoLiberado()
    {
        var pasta = Directory.CreateTempSubdirectory();
        try
        {
            Task limpeza;
            using (File.Create(Path.Combine(pasta.FullName, "teste.sqlite")))
                limpeza = ServicoSistemaTestes.ExcluirPerfisAsync(pasta);
            await limpeza;
            Xunit.Assert.False(Directory.Exists(pasta.FullName));
        }
        finally
        {
            if (Directory.Exists(pasta.FullName)) pasta.Delete(true);
        }
    }
}

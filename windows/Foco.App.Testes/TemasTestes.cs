using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Foco.App;

namespace Foco.App.Testes;

public class TemasTestes
{
    private static void EmSta(Action acao)
    {
        Exception? erro = null;
        var t = new Thread(() => { try { acao(); } catch (Exception e) { erro = e; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (erro is not null) throw new Xunit.Sdk.XunitException(erro.ToString());
    }

    [Fact]
    public void Temas_Aplicar_PreencheTodasAsChavesEAlternaCores()
    {
        EmSta(() =>
        {
            var abas = new TabControl();
            var estiloPreservado = new Style(typeof(TextBlock));
            abas.Resources["EstiloTeste"] = estiloPreservado;

            Temas.Aplicar(abas, null, Temas.Escuro);
            foreach (var chave in Temas.ChavesObrigatorias.Keys)
            {
                Assert.True(abas.Resources.Contains(chave), $"Chave ausente no tema escuro: {chave}");
                Assert.IsType<SolidColorBrush>(abas.Resources[chave]);
            }
            var fundoEscuro = ((SolidColorBrush)abas.Resources["CorFundo"]).Color;
            var destaqueEscuro = ((SolidColorBrush)abas.Resources["CorDestaque"]).Color;
            Assert.Same(estiloPreservado, abas.Resources["EstiloTeste"]);

            Temas.Aplicar(abas, null, Temas.Claro);
            foreach (var chave in Temas.ChavesObrigatorias.Keys)
            {
                Assert.True(abas.Resources.Contains(chave), $"Chave ausente no tema claro: {chave}");
                Assert.IsType<SolidColorBrush>(abas.Resources[chave]);
            }
            var fundoClaro = ((SolidColorBrush)abas.Resources["CorFundo"]).Color;
            var destaqueClaro = ((SolidColorBrush)abas.Resources["CorDestaque"]).Color;
            Assert.Same(estiloPreservado, abas.Resources["EstiloTeste"]);

            Assert.NotEqual(fundoEscuro, fundoClaro);
            Assert.NotEqual(destaqueEscuro, destaqueClaro);
        });
    }

    [Fact]
    public void Temas_Preferencia_RoundtripEFallback()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "foco-tema-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Equal(Temas.Escuro, Temas.CarregarPreferencia(pasta));

            Temas.SalvarPreferencia(Temas.Claro, pasta);
            Assert.Equal(Temas.Claro, Temas.CarregarPreferencia(pasta));

            Temas.SalvarPreferencia(Temas.Escuro, pasta);
            Assert.Equal(Temas.Escuro, Temas.CarregarPreferencia(pasta));

            File.WriteAllText(Path.Combine(pasta, "tema.txt"), "valor-invalido");
            Assert.Equal(Temas.Escuro, Temas.CarregarPreferencia(pasta));

            Temas.SalvarPreferencia("CLARO", pasta);
            Assert.Equal(Temas.Claro, Temas.CarregarPreferencia(pasta));
        }
        finally
        {
            try { Directory.Delete(pasta, true); } catch (IOException) { }
        }
    }
}

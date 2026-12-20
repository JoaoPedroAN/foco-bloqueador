using System.Threading;
using Foco.App;

namespace Foco.App.Testes;

public class InstanciaUnicaTestes
{
    [Fact]
    public void InstanciaUnica_SegundaInstancia_AcordaPrimeiraELiberaAposDispose()
    {
        var nome = "teste-" + Guid.NewGuid().ToString("N");
        using var reabriu = new ManualResetEventSlim(false);

        var primeira = new InstanciaUnica(nome, () => reabriu.Set());
        try
        {
            Assert.True(primeira.EhPrimeira);

            bool? segundaEhPrimeira = null;
            Exception? erroSegunda = null;
            var threadSegunda = new Thread(() =>
            {
                try
                {
                    using var segunda = new InstanciaUnica(nome, () => { });
                    segundaEhPrimeira = segunda.EhPrimeira;
                }
                catch (Exception e) { erroSegunda = e; }
            })
            { IsBackground = true };
            threadSegunda.Start();
            Assert.True(threadSegunda.Join(TimeSpan.FromSeconds(5)), "A segunda instância não terminou em até 5 s.");
            Assert.Null(erroSegunda);
            Assert.False(segundaEhPrimeira);
            Assert.True(reabriu.Wait(TimeSpan.FromSeconds(5)), "A segunda instância deveria acordar a primeira em até 5 s.");
        }
        finally
        {
            primeira.Dispose();
            primeira.Dispose(); // idempotente
        }

        using var terceira = new InstanciaUnica(nome, () => { });
        Assert.True(terceira.EhPrimeira);
    }
}

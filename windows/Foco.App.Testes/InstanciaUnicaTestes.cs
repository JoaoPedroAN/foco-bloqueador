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

            using (var segunda = new InstanciaUnica(nome, () => { }))
            {
                Assert.False(segunda.EhPrimeira);
                Assert.True(reabriu.Wait(TimeSpan.FromSeconds(2)), "A segunda instância deveria acordar a primeira em até 2 s.");
            }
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

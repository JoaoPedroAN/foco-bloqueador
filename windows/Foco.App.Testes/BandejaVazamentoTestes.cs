using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using Foco.App;
using Foco.Nucleo;

namespace Foco.App.Testes;

/// <summary>
/// W06 rodada 3: o ícone da bandeja era redesenhado todo segundo com Icon.FromHandle(GetHicon()) sem DestroyIcon.
/// Cada troca vazava 1 objeto USER e 3 de GDI; com ~10.000 o Windows recusa e o app caía em ~55 min.
/// </summary>
public class BandejaVazamentoTestes
{
    [DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr processo, uint tipo);
    private const uint Gdi = 0, User = 1;
    private const int Margem = 20;

    private static (uint gdi, uint user) Medir()
    {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        using var p = Process.GetCurrentProcess();
        return (GetGuiResources(p.Handle, Gdi), GetGuiResources(p.Handle, User));
    }

    private static void EmSta(Action acao)
    {
        Exception? erro = null;
        var t = new Thread(() => { try { acao(); } catch (Exception e) { erro = e; } });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        if (erro is not null) throw new Xunit.Sdk.XunitException(erro.ToString());
    }

    [Fact]
    public void Bandeja_RedesenharMuitasVezes_NaoVazaObjetosGdi()
    {
        EmSta(() =>
        {
            using (var aquecer = Bandeja.Desenhar("1", true)) { } // primeira chamada carrega fontes e GDI+
            var antes = Medir();
            Icon? atual = null;
            for (var i = 0; i < 1000; i++)
            {
                var novo = Bandeja.Desenhar((i % 90).ToString(), i % 2 == 0);
                atual?.Dispose();          // igual ao Bandeja.Trocar
                atual = novo;
            }
            atual?.Dispose();
            var depois = Medir();
            Assert.True(depois.gdi <= antes.gdi + Margem, $"GDI: {antes.gdi} -> {depois.gdi} depois de 1000 trocas");
            Assert.True(depois.user <= antes.user + Margem, $"USER: {antes.user} -> {depois.user} depois de 1000 trocas");
        });
    }

    [Fact]
    public void Bandeja_AtualizarMilVezesComTextoDiferente_NaoVazaObjetosGdi()
    {
        EmSta(() =>
        {
            using var bandeja = new Bandeja();
            bandeja.Atualizar(new TextoBandeja("1", "Foco: teste", true));
            var antes = Medir();
            for (var i = 0; i < 1000; i++) bandeja.Atualizar(new TextoBandeja((i % 90).ToString(), "Foco: teste", i % 2 == 0));
            var depois = Medir();
            Assert.True(depois.gdi <= antes.gdi + Margem, $"GDI: {antes.gdi} -> {depois.gdi}");
            Assert.True(depois.user <= antes.user + Margem, $"USER: {antes.user} -> {depois.user}");
        });
    }

    [Fact]
    public void Bandeja_IconeDesenhado_ContinuaValidoDepoisDeLiberarOHandle()
    {
        EmSta(() =>
        {
            using var icone = Bandeja.Desenhar("45", true);
            using var bmp = icone.ToBitmap();            // se o HICON estivesse destruído por baixo, isto falharia
            Assert.Equal(32, bmp.Width);
            Assert.True(bmp.GetPixel(16, 16).A > 0);
        });
    }

    [Fact]
    public void Bandeja_SoRedesenhaQuandoOTextoMuda()
    {
        EmSta(() =>
        {
            using var bandeja = new Bandeja();
            bandeja.Atualizar(new TextoBandeja("45", "Foco: teste", true));
            var antes = bandeja.Redesenhos;
            for (var i = 0; i < 50; i++) bandeja.Atualizar(new TextoBandeja("45", $"Foco: faltam 00:44:{i:00}", true));
            Assert.Equal(antes, bandeja.Redesenhos);          // a dica muda a cada segundo, o ícone não
            bandeja.Atualizar(new TextoBandeja("44", "Foco: teste", true));
            Assert.Equal(antes + 1, bandeja.Redesenhos);
        });
    }

    [Fact]
    public void App_RegistrarErro_GravaNoLogENaoLancaMesmoComPastaInvalida()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "foco-log-" + Guid.NewGuid().ToString("N"));
        try
        {
            App.RegistrarErro("interface", new InvalidOperationException("falha de desenho"), pasta);
            var texto = File.ReadAllText(Path.Combine(pasta, "app.log"));
            Assert.Contains("[interface]", texto);
            Assert.Contains("falha de desenho", texto);
            App.RegistrarErro("x", new Exception("y"), "Z:\\pasta\\que\\nao\\existe\\<>|"); // não pode lançar
        }
        finally { try { Directory.Delete(pasta, true); } catch (IOException) { } }
    }
}

using System.Drawing;
using Foco.Nucleo;

namespace Foco.App;

/// <summary>Ícone na bandeja do Windows: mostra o tempo restante (minutos no ícone, contagem completa ao passar o mouse).</summary>
public sealed class Bandeja : IDisposable
{
    private readonly System.Windows.Forms.NotifyIcon _icone = new() { Visible = true };
    private Icon? _atual;

    public event Action? AoAbrir;
    public event Action? AoSair;

    public Bandeja()
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Abrir o Foco", null, (_, _) => AoAbrir?.Invoke());
        menu.Items.Add("Fechar este programa (o bloqueio continua)", null, (_, _) => AoSair?.Invoke());
        _icone.ContextMenuStrip = menu;
        _icone.DoubleClick += (_, _) => AoAbrir?.Invoke();
        Atualizar(null);
    }

    public void Atualizar(StatusViewModel? s)
    {
        string texto, dica;
        if (s is { SessaoAtiva: true })
        {
            var minutos = (int)Math.Ceiling(s.Restante.TotalMinutes);
            texto = minutos >= 100 ? $"{minutos / 60}h" : minutos.ToString();
            dica = $"Foco: faltam {s.RestanteTexto} (até {s.BloqueioAteTexto})";
        }
        else if (s is { ServicoDisponivel: false }) { texto = "!"; dica = "Foco: serviço indisponível"; }
        else { texto = "F"; dica = "Foco: sem sessão"; }
        _icone.Text = dica.Length > 63 ? dica[..63] : dica;
        Trocar(Desenhar(texto, s is { SessaoAtiva: true }));
    }

    private static Icon Desenhar(string texto, bool ativa)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var fundo = new SolidBrush(ativa ? Color.FromArgb(31, 78, 121) : Color.FromArgb(90, 90, 90));
            g.FillEllipse(fundo, 0, 0, 31, 31);
            using var fonte = new Font("Segoe UI", texto.Length > 2 ? 11 : 15, FontStyle.Bold, GraphicsUnit.Pixel);
            var tam = g.MeasureString(texto, fonte);
            g.DrawString(texto, fonte, Brushes.White, (32 - tam.Width) / 2, (32 - tam.Height) / 2);
        }
        var h = bmp.GetHicon();
        return Icon.FromHandle(h);
    }

    private void Trocar(Icon novo)
    {
        var antigo = _atual;
        _atual = novo;
        _icone.Icon = novo;
        antigo?.Dispose();
    }

    public void Dispose()
    {
        _icone.Visible = false;
        _icone.Dispose();
        _atual?.Dispose();
    }
}

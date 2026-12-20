using System.Drawing;
using System.Runtime.InteropServices;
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
        menu.Items.Add(TextoBandeja.ItensDoMenu[0], null, (_, _) => AoAbrir?.Invoke());
        menu.Items.Add(TextoBandeja.ItensDoMenu[1], null, (_, _) => AoSair?.Invoke());
        _icone.ContextMenuStrip = menu;
        _icone.DoubleClick += (_, _) => AoAbrir?.Invoke();
        _icone.BalloonTipClicked += (_, _) => AoAbrir?.Invoke();
        Atualizar(null);
    }

    public int Redesenhos { get; private set; }

    public void Avisar(string mensagem)
    {
        if (!_liberado)
            _icone.ShowBalloonTip(8000, "Foco pessoal", mensagem, System.Windows.Forms.ToolTipIcon.Warning);
    }

    public void Atualizar(StatusViewModel? s) =>
        Atualizar(s is null ? new TextoBandeja("F", "Foco: sem sessão", false) : TextoBandeja.De(s));

    public void Atualizar(TextoBandeja b)
    {
        _icone.Text = b.Dica;
        // o desenho só muda quando o texto ou a cor mudam (no máximo 1 vez por minuto), não a cada segundo
        if (_atual is not null && b.Texto == _ultimoTexto && b.SessaoAtiva == _ultimaAtiva) return;
        (_ultimoTexto, _ultimaAtiva) = (b.Texto, b.SessaoAtiva);
        Redesenhos++;
        Trocar(Desenhar(b.Texto, b.SessaoAtiva));
    }

    private string? _ultimoTexto;
    private bool _ultimaAtiva;

    /// <summary>O ícone em si (32x32), público para o teste salvar um PNG dele.</summary>
    public static Bitmap DesenharBitmap(string texto, bool ativa)
    {
        var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        g.Clear(Color.Transparent);
        var corFundo = ativa ? Color.FromArgb(0x20, 0x23, 0x27) : Color.FromArgb(0x29, 0x2D, 0x32);
        var corAnel = ativa ? Color.FromArgb(0xD4, 0xEE, 0x5E) : Color.FromArgb(0x71, 0x76, 0x84);
        var corTexto = ativa ? Color.FromArgb(0xD4, 0xEE, 0x5E) : Color.FromArgb(0xE9, 0xEA, 0xEE);
        var espessura = ativa ? 2f : 1.5f;
        using var fundo = new SolidBrush(corFundo);
        using var anel = new Pen(corAnel, espessura);
        using var pincelTexto = new SolidBrush(corTexto);
        g.FillEllipse(fundo, 1f, 1f, 29f, 29f);
        g.DrawEllipse(anel, 1f, 1f, 29f, 29f);
        using var fonte = new Font("Segoe UI", texto.Length > 2 ? 11 : 14, FontStyle.Bold, GraphicsUnit.Pixel);
        using var formato = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(texto, fonte, pincelTexto, new RectangleF(0f, 0.5f, 32f, 31f), formato);
        return bmp;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);

    /// <summary>
    /// Devolve um Icon dono dos próprios dados. O HICON de GetHicon() é destruído aqui mesmo (DestroyIcon):
    /// Icon.FromHandle não assume a posse dele e, sem isso, cada chamada vazava objetos GDI/USER.
    /// </summary>
    public static Icon Desenhar(string texto, bool ativa)
    {
        using var bmp = DesenharBitmap(texto, ativa);
        var h = bmp.GetHicon();
        try
        {
            using var emprestado = Icon.FromHandle(h);
            return (Icon)emprestado.Clone();
        }
        finally { DestroyIcon(h); }
    }

    private void Trocar(Icon novo)
    {
        var antigo = _atual;
        _atual = novo;
        _icone.Icon = novo;
        antigo?.Dispose();
    }

    private bool _liberado;

    public void Dispose()
    {
        if (_liberado) return; // Sair() e OnExit() chamam os dois
        _liberado = true;
        _icone.Visible = false;
        _icone.ContextMenuStrip?.Dispose();
        _icone.Icon = null;
        _icone.Dispose();
        _atual?.Dispose();
        _atual = null;
    }
}

namespace Foco.Nucleo;

/// <summary>O que o ícone da bandeja mostra (regra pura, sem janela): texto curto no ícone, dica ao passar o mouse e itens do menu.</summary>
public readonly record struct TextoBandeja(string Texto, string Dica, bool SessaoAtiva)
{
    /// <summary>Itens do menu da bandeja. Nenhum deles interfere na sessão: fechar o app não solta o bloqueio.</summary>
    public static IReadOnlyList<string> ItensDoMenu { get; } = ["Abrir o Foco", "Fechar este programa (o bloqueio continua)"];

    public static TextoBandeja De(StatusViewModel s)
    {
        string texto, dica;
        if (s.SessaoAtiva)
        {
            var minutos = (int)Math.Ceiling(s.Restante.TotalMinutes);
            texto = minutos >= 100 ? $"{minutos / 60}h" : minutos.ToString();
            dica = $"Foco: faltam {s.RestanteTexto} (até {s.BloqueioAteTexto})";
        }
        else if (s.Estado == EstadoServico.Indisponivel) { texto = "!"; dica = "Foco: serviço indisponível"; }
        else { texto = "F"; dica = "Foco: sem sessão"; }
        if (s.ServicoDisponivel && s.Proxima.Length > 0)
            dica = (s.SessaoAtiva ? $"Foco: {s.RestanteTexto}" : "Foco") + " · " + s.Proxima;
        if (s.AlertaExtensoes.Length > 0)
        {
            texto = "!";
            dica = "Foco · extensão sem contato · abra para conferir";
        }
        if (s.ServicoDisponivel && s.Aviso.Length > 0)
        {
            texto = "!";
            dica = s.SessaoAtiva && !s.AguardandoLimpeza ? "Foco · proteção incompleta" : "Foco · recuperação pendente";
        }
        if (dica.Length > 63) dica = dica[..63]; // limite do NotifyIcon.Text
        return new(texto, dica, s.SessaoAtiva);
    }
}

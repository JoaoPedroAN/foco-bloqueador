namespace Foco.Nucleo;

public enum MotivoRecusa { MuitoCurta, MuitoLonga }

public static class MotivoRecusaExtensoes
{
    /// <summary>Texto usado em especificacao/casos-sessao.json.</summary>
    public static string ParaTexto(this MotivoRecusa m) => m == MotivoRecusa.MuitoCurta ? "muito_curta" : "muito_longa";
}

/// <summary>Resultado de tentar iniciar uma sessão.</summary>
public sealed record ResultadoIniciar(Sessao? Sessao, MotivoRecusa? Motivo)
{
    public bool Aceita => Sessao is not null;
}

/// <summary>
/// Sessão de bloqueio (regras R1, R2, P1–P3). Não existe operação de parar: ela só termina quando o tempo acaba.
/// Enquanto o programa está ligado, o tempo vem SÓ do contador monotônico; o relógio do sistema não influi.
/// </summary>
public sealed class Sessao
{
    private readonly IRelogioMonotonico _monotonico;
    private readonly TimeSpan _restanteNaAncora;
    private readonly TimeSpan _ancora;
    private readonly DateTimeOffset _ultimoHorarioSalvo;
    private readonly long _duracaoSegundos;

    public DateTimeOffset InicioUtc { get; }
    /// <summary>Horário absoluto previsto de término.</summary>
    public DateTimeOffset FimUtc { get; }

    private Sessao(IRelogioMonotonico monotonico, DateTimeOffset inicio, DateTimeOffset fim,
        long duracaoSegundos, TimeSpan restanteNaAncora, DateTimeOffset ultimoHorario)
    {
        _monotonico = monotonico;
        _ancora = monotonico.Agora;
        InicioUtc = inicio;
        FimUtc = fim;
        _duracaoSegundos = duracaoSegundos;
        _restanteNaAncora = restanteNaAncora;
        _ultimoHorarioSalvo = ultimoHorario;
    }

    /// <summary>Hora em que mais se confia: a da rede; sem rede, o relógio do sistema.</summary>
    private static DateTimeOffset HoraDeInicio(Relogios r) => r.Rede.ObterHoraUtc() ?? r.Sistema.AgoraUtc;

    public static ResultadoIniciar Iniciar(TimeSpan duracao, Relogios relogios, Limites limites)
    {
        if (duracao < limites.Minima) return new(null, MotivoRecusa.MuitoCurta);
        if (duracao > limites.Maxima) return new(null, MotivoRecusa.MuitoLonga);
        var inicio = HoraDeInicio(relogios);
        var sessao = new Sessao(relogios.Monotonico, inicio, inicio + duracao,
            (long)duracao.TotalSeconds, duracao, inicio);
        return new(sessao, null);
    }

    /// <summary>
    /// Reconstrói a sessão depois de um reinício (seção 3.4): usa a hora da rede; sem rede, o maior entre o
    /// relógio do sistema e o último horário salvo (assim atrasar o relógio não estende a sessão).
    /// </summary>
    public static Sessao Restaurar(EstadoSessao estado, Relogios relogios)
    {
        var duracao = TimeSpan.FromSeconds(estado.DuracaoSegundos);
        var agora = relogios.Rede.ObterHoraUtc()
                    ?? Max(relogios.Sistema.AgoraUtc, estado.UltimoHorarioUtc);
        var restante = estado.FimUtc - agora;
        if (restante < TimeSpan.Zero) restante = TimeSpan.Zero;
        if (restante > duracao) restante = duracao;
        return new Sessao(relogios.Monotonico, estado.InicioUtc, estado.FimUtc,
            estado.DuracaoSegundos, restante, estado.UltimoHorarioUtc);
    }

    /// <summary>Tempo que falta (nunca negativo, nunca maior do que no instante da âncora).</summary>
    public TimeSpan TempoRestante
    {
        get
        {
            var decorrido = _monotonico.Agora - _ancora;
            if (decorrido < TimeSpan.Zero) decorrido = TimeSpan.Zero;
            var restante = _restanteNaAncora - decorrido;
            return restante < TimeSpan.Zero ? TimeSpan.Zero : restante;
        }
    }

    /// <summary>Verdadeiro enquanto ainda falta tempo. Vira falso sozinha, sem ninguém pedir.</summary>
    public bool Ativa => TempoRestante > TimeSpan.Zero;

    /// <summary>Foto do estado para gravar em disco. O "último horário" é estimado pelo monotônico, não pelo relógio do sistema.</summary>
    public EstadoSessao GerarEstado()
    {
        var estimado = FimUtc - TempoRestante;
        return new EstadoSessao(InicioUtc, FimUtc, _duracaoSegundos, Max(_ultimoHorarioSalvo, estimado));
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a >= b ? a : b;
}

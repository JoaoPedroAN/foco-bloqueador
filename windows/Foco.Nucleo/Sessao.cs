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
    private TimeSpan _restanteNaAncora;
    private TimeSpan _ancora;
    private DateTimeOffset _ultimoHorarioSalvo;
    private readonly long _duracaoSegundos;

    public DateTimeOffset InicioUtc { get; private set; }
    /// <summary>Horário absoluto previsto de término.</summary>
    public DateTimeOffset FimUtc { get; private set; }

    /// <summary>A sessão começou sem hora da rede: FimUtc veio do relógio do sistema (que pode estar errado). Ver <see cref="ReancorarFim"/>.</summary>
    public bool IniciadaSemRede { get; private set; }

    /// <summary>
    /// Verdadeiro quando a sessão foi restaurada SEM hora da rede: o relógio do sistema foi ignorado e ela dura
    /// no máximo o que faltava ao desligar. Fica assim até <see cref="Ressincronizar"/> achar a hora da rede.
    /// </summary>
    public bool Provisoria { get; private set; }

    private Sessao(IRelogioMonotonico monotonico, DateTimeOffset inicio, DateTimeOffset fim,
        long duracaoSegundos, TimeSpan restanteNaAncora, DateTimeOffset ultimoHorario, bool provisoria = false, bool iniciadaSemRede = false)
    {
        Provisoria = provisoria;
        IniciadaSemRede = iniciadaSemRede;
        _monotonico = monotonico;
        _ancora = monotonico.Agora;
        InicioUtc = inicio;
        FimUtc = fim;
        _duracaoSegundos = duracaoSegundos;
        _restanteNaAncora = restanteNaAncora;
        _ultimoHorarioSalvo = ultimoHorario;
    }


    public static ResultadoIniciar Iniciar(TimeSpan duracao, Relogios relogios, Limites limites)
    {
        if (duracao < limites.Minima || duracao.Ticks % TimeSpan.TicksPerSecond != 0) return new(null, MotivoRecusa.MuitoCurta);
        if (duracao > limites.Maxima) return new(null, MotivoRecusa.MuitoLonga);
        var horaRede = relogios.Rede.ObterHoraUtc();
        var inicio = horaRede ?? relogios.Sistema.AgoraUtc;
        var sessao = new Sessao(relogios.Monotonico, inicio, inicio + duracao,
            (long)duracao.TotalSeconds, duracao, inicio, provisoria: horaRede is null, iniciadaSemRede: horaRede is null);
        return new(sessao, null);
    }

    /// <summary>
    /// Reconstrói a sessão depois de um reinício. Com hora da rede: restante = FimUtc − hora da rede.
    /// Sem rede: o relógio do sistema é IGNORADO (P3: adiantá-lo não pode encerrar a sessão) e vale o último
    /// horário salvo; a sessão fica <see cref="Provisoria"/> e dura no máximo o que faltava ao desligar, até
    /// <see cref="Ressincronizar"/> encontrar a hora da rede. (Troca da fórmula da seção 3.4: revisão W01 r1.)
    /// </summary>
    public static Sessao Restaurar(EstadoSessao estado, Relogios relogios)
    {
        var horaRede = relogios.Rede.ObterHoraUtc();
        // Sessão nascida sem rede: o FimUtc veio do relógio do sistema e não é confiável nem com rede agora;
        // trata como provisória (vale o que faltava) até ReancorarFim refazer o fim com a hora da rede.
        var confiavel = horaRede is not null && !estado.IniciadaSemRede;
        var agora = estado.UltimoHorarioUtc;
        if (relogios.Monotonico is RelogioMonotonicoReal && estado.Marca?.Decorrido(MarcaDeTempo.Capturar()) is { } tempo)
            agora = tempo >= estado.FimUtc - agora ? estado.FimUtc : agora + tempo;
        if (confiavel) agora = Max(agora, horaRede!.Value);
        return new Sessao(relogios.Monotonico, estado.InicioUtc, estado.FimUtc, estado.DuracaoSegundos,
            RestanteEntre(estado.FimUtc, agora, estado.DuracaoSegundos), estado.UltimoHorarioUtc, !confiavel, estado.IniciadaSemRede);
    }

    private static TimeSpan RestanteEntre(DateTimeOffset fim, DateTimeOffset agora, long duracaoSegundos)
    {
        var restante = fim - agora;
        var duracao = TimeSpan.FromSeconds(duracaoSegundos);
        if (restante < TimeSpan.Zero) return TimeSpan.Zero;
        return restante > duracao ? duracao : restante;
    }

    /// <summary>
    /// Se a sessão está provisória e agora há hora da rede, recalcula o restante = FimUtc − hora da rede
    /// (entre 0 e a duração) e deixa de ser provisória. Sem rede, ou numa sessão normal, não muda nada.
    /// </summary>
    public void Ressincronizar(Relogios relogios)
    {
        if (!Provisoria && !IniciadaSemRede) return;
        var horaRede = relogios.Rede.ObterHoraUtc();
        if (horaRede is null) return;
        if (IniciadaSemRede)
        {
            // O FimUtc não é confiável: o restante (monotônico) fica como está e só o fim absoluto é refeito.
            ReancorarFim(relogios);
            Provisoria = false;
            return;
        }
        var novo = RestanteEntre(FimUtc, horaRede.Value, _duracaoSegundos);
        var atual = TempoRestante;
        _restanteNaAncora = novo < atual ? novo : atual; // a rede nunca alonga a sessão: só a encurta
        _ancora = _monotonico.Agora;
        Provisoria = false;
    }

    /// <summary>
    /// Sessão iniciada sem rede: quando a hora da rede aparece, refaz FimUtc = hora da rede + TempoRestante
    /// (o tempo que falta, medido pelo contador monotônico, não muda). Devolve true se refez.
    /// </summary>
    public bool ReancorarFim(Relogios relogios)
    {
        if (!IniciadaSemRede) return false;
        var horaRede = relogios.Rede.ObterHoraUtc();
        if (horaRede is null) return false;
        FimUtc = horaRede.Value + TempoRestante;
        InicioUtc = FimUtc - TimeSpan.FromSeconds(_duracaoSegundos);
        _ultimoHorarioSalvo = horaRede.Value;
        IniciadaSemRede = false;
        return true;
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
        return new EstadoSessao(InicioUtc, FimUtc, _duracaoSegundos, Max(_ultimoHorarioSalvo, estimado), IniciadaSemRede)
            { Marca = _monotonico is RelogioMonotonicoReal ? MarcaDeTempo.Capturar() : null };
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a >= b ? a : b;
}

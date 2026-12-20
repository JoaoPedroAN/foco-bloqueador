using System.Globalization;
using System.Text.Json.Serialization;

namespace Foco.Nucleo;

// Dias ISO 1=segunda ... 7=domingo. O dia é sempre o do início.
[method: JsonConstructor]
public sealed record Horario([property: JsonRequired] int[] Dias, [property: JsonRequired] string Inicio,
    [property: JsonRequired] string Fim, [property: JsonRequired] bool Ligado)
{
    static int Minutos(string texto) => TimeOnly.TryParseExact(texto, "HH:mm", CultureInfo.InvariantCulture,
        DateTimeStyles.None, out var h) ? h.Hour * 60 + h.Minute : -1;
    internal int Comeco => Minutos(Inicio);
    internal int Duracao => (Minutos(Fim) - Comeco + 1440) % 1440;
    public bool Valido() => Dias is { Length: >= 1 and <= 7 } && Dias.All(d => d is >= 1 and <= 7)
        && Dias.Distinct().Count() == Dias.Length && Comeco >= 0 && Minutos(Fim) >= 0 && Duracao is >= 5 and <= 720;

    internal IEnumerable<int> MinutosDaSemana()
    {
        if (!Ligado) yield break;
        var duracao = Duracao;
        var inicio = Comeco;
        foreach (var dia in Dias)
            for (int i = 0; i < duracao; i++) yield return ((dia - 1) * 1440 + inicio + i) % 10080;
    }
}

public sealed record SituacaoAgenda(bool Ativa, DateTimeOffset? Fim, DateTimeOffset? Proxima)
{
    public DateTimeOffset? ProximaMudanca => Ativa ? Fim : Proxima;
}

public sealed record Agenda([property: JsonRequired] Horario[] Horarios, Horario[]? Pendente = null,
    DateTimeOffset? ValeEm = null)
{
    static bool FormatoValido(Horario[]? itens) => itens is { Length: <= 256 } && itens.All(h => h?.Valido() == true);
    static bool SemIntervalo(bool[] mapa) => Array.IndexOf(mapa, false) < 0;
    public static bool Valida(Horario[]? itens) => FormatoValido(itens) && !SemIntervalo(Semana(itens!));

    public Agenda Avancar(DateTimeOffset agora) => agora >= ValeEm ? new(Pendente!) : this;
    public Agenda Cancelar() => new(Horarios);

    static bool[] Semana(IEnumerable<Horario> itens)
    {
        var mapa = new bool[10080];
        foreach (var h in itens)
            foreach (var i in h.MinutosDaSemana()) mapa[i] = true;
        return mapa;
    }

    static int Indice(DateTimeOffset hora, TimeZoneInfo fuso)
    {
        var h = TimeZoneInfo.ConvertTime(hora, fuso);
        return (((int)h.DayOfWeek + 6) % 7) * 1440 + h.Hour * 60 + h.Minute;
    }

    // Compara toda a semana, inclusive os minutos de segunda herdados do domingo.
    // O cliente só propõe horários. A união e o prazo pertencem ao serviço.
    public (Agenda Estado, string? Erro) Salvar(Horario[] proposta, DateTimeOffset agora, TimeZoneInfo fuso)
    {
        if (!FormatoValido(proposta)) return (this, "Escolha dias e horários válidos de 5 minutos a 12 horas.");
        if (agora >= ValeEm) return Avancar(agora).Salvar(proposta, agora, fuso);
        var atual = Semana(Horarios);
        var destino = Semana(proposta);
        if (SemIntervalo(destino))
            return (this, "Deixe pelo menos um intervalo livre na semana para poder reduzir a agenda.");
        bool Perde(Horario h) => h.MinutosDaSemana().Any(i => !destino[i]);
        if (!Horarios.Any(Perde)) return (new(proposta), null);
        // Aumentar a proposta pendente não adianta nem reinicia o prazo original.
        var novaReducao = Pendente is null || Pendente.Any(Perde);
        if (novaReducao && atual[Indice(agora, fuso)])
            return (this, "Não é possível reduzir a agenda durante um horário ativo.");
        // Ao cancelar a redução, toda a união continua em vigor.
        if (Enumerable.Range(0, atual.Length).All(i => atual[i] || destino[i]))
            return (this, "A espera de 24 horas bloquearia a semana inteira. Deixe um intervalo livre em comum com a agenda atual.");
        var retidos = Horarios.Where(h => !h.Ligado || Perde(h)).ToArray();
        var mapa = Semana(retidos);
        var uniao = retidos.Concat(proposta.Where(h => h.Ligado && h.MinutosDaSemana().Any(i => !mapa[i]))).ToList();
        if (uniao.Count > 256) return (this, "A agenda comporta até 256 horários.");
        return (new(uniao.ToArray(), proposta, novaReducao ? agora.AddHours(24) : ValeEm), null);
    }

    // Percorrer em UTC respeita saltos e repetições de hora civil. Oito dias
    // após a última alteração cobrem a semana inteira mesmo na troca de fuso.
    public SituacaoAgenda Consultar(DateTimeOffset agora, TimeZoneInfo fuso, TimeSpan manual = default)
    {
        if (Horarios.Length == 0 && Pendente is null)
            return new(manual > TimeSpan.Zero, manual > TimeSpan.Zero ? agora + manual : null, null);
        var antes = Semana(Horarios);
        var depois = Pendente is null ? antes : Semana(Pendente);
        bool Em(DateTimeOffset t) => (t >= ValeEm ? depois : antes)[Indice(t, fuso)];
        var ate = agora + manual;
        var ativa = Em(agora) || manual > TimeSpan.Zero;
        DateTimeOffset? fim = null, proxima = null;
        // A transição de verão pode eliminar a única lacuna da primeira semana.
        var limite = (ValeEm > ate ? ValeEm.Value : ate).AddDays(15);
        var anterior = Em(agora);
        for (var t = agora; t < limite;)
        {
            var proximo = t.AddTicks(TimeSpan.TicksPerMinute - t.Ticks % TimeSpan.TicksPerMinute);
            if (ate > t && ate < proximo) proximo = ate;
            if (ValeEm > t && ValeEm < proximo) proximo = ValeEm.Value;
            t = proximo;
            var em = Em(t);
            if (!anterior && em) proxima ??= t;
            if (ativa && t >= ate && !em) fim ??= t;
            if ((!ativa || fim != null) && proxima != null) break;
            anterior = em;
        }
        return new(ativa, fim, proxima);
    }
}

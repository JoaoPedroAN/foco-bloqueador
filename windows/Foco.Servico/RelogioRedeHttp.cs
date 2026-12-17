using Foco.Nucleo;

namespace Foco.Servico;

/// <summary>
/// Hora da internet: mediana do cabeçalho "Date" de 3 sites; só vale com pelo menos 2 respostas que concordem
/// (diferença de até 5 min). <see cref="ObterHoraUtc"/> só lê o cache (nunca bloqueia): a hora do cache anda junto com o contador monotônico.
/// </summary>
public sealed class RelogioRedeHttp : IRelogioRede
{
    private static readonly TimeSpan ToleranciaEntreFontes = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ValidadeDoCache = TimeSpan.FromHours(1);
    private readonly IReadOnlyList<Func<DateTimeOffset?>> _fontes;
    private readonly IRelogioMonotonico _mono;
    private DateTimeOffset? _hora;
    private TimeSpan _ancora;
    private readonly object _trava = new();

    public RelogioRedeHttp(IEnumerable<Func<DateTimeOffset?>> fontes, IRelogioMonotonico monotonico)
    {
        _fontes = fontes.ToList();
        _mono = monotonico;
    }

    /// <summary>Os três sites padrão (HEAD, só lê o cabeçalho Date).</summary>
    public static RelogioRedeHttp Padrao(IRelogioMonotonico monotonico)
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        Func<DateTimeOffset?> Fonte(string url) => () =>
        {
            using var req = new HttpRequestMessage(HttpMethod.Head, url);
            using var resp = http.Send(req, HttpCompletionOption.ResponseHeadersRead);
            return resp.Headers.Date;
        };
        return new RelogioRedeHttp([Fonte("https://www.microsoft.com"), Fonte("https://www.cloudflare.com"), Fonte("https://www.google.com")], monotonico);
    }

    /// <summary>Consulta as fontes (em paralelo) e guarda a hora se houver consenso. Pode demorar alguns segundos.</summary>
    public void Atualizar()
    {
        var tarefas = _fontes.Select(f => Task.Run(() => { try { return f(); } catch (Exception) { return (DateTimeOffset?)null; } })).ToArray();
        Task.WaitAll(tarefas, TimeSpan.FromSeconds(8));
        var horas = tarefas.Where(t => t.IsCompletedSuccessfully && t.Result is not null).Select(t => t.Result!.Value).OrderBy(h => h).ToList();
        if (horas.Count < 2 || horas[^1] - horas[0] > ToleranciaEntreFontes) return;
        var mediana = horas[horas.Count / 2];
        lock (_trava) { _hora = mediana; _ancora = _mono.Agora; }
    }

    public DateTimeOffset? ObterHoraUtc()
    {
        lock (_trava)
        {
            if (_hora is null) return null;
            var idade = _mono.Agora - _ancora;
            return idade > ValidadeDoCache ? null : _hora.Value + idade;
        }
    }
}

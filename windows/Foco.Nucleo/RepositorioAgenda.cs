using System.Text.Json;

namespace Foco.Nucleo;

public sealed record RegistroAgenda(Agenda Agenda, DateTimeOffset UltimaHora, bool PrazoSemRede)
{
    public MarcaDeTempo? Marca { get; init; }
}

public sealed class AgendaInseguraException(string mensagem)
    : JsonException(mensagem);

public sealed class PendenciaInvalidaException(RegistroAgenda vigente)
    : JsonException("Pendência inválida na agenda.")
{
    public RegistroAgenda Vigente { get; } = vigente;
}

public sealed class RepositorioAgenda(string caminho, Action? antesDaTroca = null)
{
    static void Validar(RegistroAgenda? r, bool leitura)
    {
        if (r?.Agenda is not { } a || !Agenda.FormatoValido(a.Horarios))
            throw new JsonException("Registro de agenda inválido.");
        if (!Agenda.TemJanelaLivreSegura(a.Horarios))
        {
            const string msg = "A agenda não deixa pelo menos 30 minutos de intervalo livre seguido a cada 24 horas.";
            if (leitura) throw new AgendaInseguraException(msg);
            throw new JsonException(msg);
        }
        if (r.UltimaHora.Year is 1 or 9999 || a.ValeEm?.Year is 1 or 9999 ||
            a.ValeEm is { } prazo && (prazo <= r.UltimaHora || prazo - r.UltimaHora > TimeSpan.FromDays(1)) ||
            (a.Pendente is null) != (a.ValeEm is null) ||
            a.Pendente != null && (!Agenda.Valida(a.Pendente) || !Agenda.TemJanelaLivreSegura(a.Horarios.Concat(a.Pendente))))
        {
            if (leitura) throw new PendenciaInvalidaException(r with { Agenda = a.Cancelar(), PrazoSemRede = false });
            throw new JsonException("Pendência inválida na agenda.");
        }
    }

    public RegistroAgenda? Carregar()
    {
        try
        {
            var r = JsonSerializer.Deserialize<RegistroAgenda>(File.ReadAllBytes(caminho));
            Validar(r, leitura: true);
            return r;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    public void Salvar(RegistroAgenda registro)
    {
        Validar(registro, leitura: false);
        GravacaoAtomica.Salvar(caminho, JsonSerializer.SerializeToUtf8Bytes(registro), antesDaTroca);
    }
}

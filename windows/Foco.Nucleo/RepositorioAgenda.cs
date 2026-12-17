using System.Text.Json;

namespace Foco.Nucleo;

public sealed record RegistroAgenda(Agenda Agenda, DateTimeOffset UltimaHora, bool PrazoSemRede);

public sealed class PendenciaInvalidaException(RegistroAgenda vigente)
    : JsonException("Pendência inválida na agenda.")
{
    public RegistroAgenda Vigente { get; } = vigente;
}

public sealed class RepositorioAgenda(string caminho, Action? antesDaTroca = null)
{
    static void Validar(RegistroAgenda? r, bool leitura)
    {
        if (r?.Agenda is not { } a || r.UltimaHora == default || !Agenda.Valida(a.Horarios))
            throw new JsonException("Registro de agenda inválido.");
        if ((a.Pendente is null) != (a.ValeEm is null) || a.Pendente != null && !Agenda.Valida(a.Pendente))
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
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(caminho))!);
        var temp = caminho + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, registro);
            stream.Flush(true);
        }
        antesDaTroca?.Invoke();
        File.Move(temp, caminho, true);
    }
}

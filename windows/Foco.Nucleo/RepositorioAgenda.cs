using System.Text.Json;

namespace Foco.Nucleo;

public sealed record RegistroAgenda(Agenda Agenda, DateTimeOffset UltimaHora, bool PrazoSemRede);

public sealed class RepositorioAgenda(string caminho, Action? antesDaTroca = null)
{
    public RegistroAgenda? Carregar()
    {
        try
        {
            var r = JsonSerializer.Deserialize<RegistroAgenda>(File.ReadAllBytes(caminho));
            if (r?.Agenda is not { } a || r.UltimaHora == default || !Agenda.Valida(a.Horarios)
                || (a.Pendente is null) != (a.ValeEm is null) || a.Pendente != null && !Agenda.Valida(a.Pendente))
                throw new JsonException("Registro de agenda inválido.");
            return r;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    public void Salvar(RegistroAgenda registro)
    {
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

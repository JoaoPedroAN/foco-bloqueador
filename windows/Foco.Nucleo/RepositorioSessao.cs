using System.Text.Json;

namespace Foco.Nucleo;

/// <summary>sessao.json existe mas não pôde ser lido. Nunca tratar como "sem sessão": isso soltaria o bloqueio.</summary>
public sealed class SessaoCorrompidaException : Exception
{
    public SessaoCorrompidaException(string mensagem, Exception? interna = null) : base(mensagem, interna) { }
}

/// <summary>Grava e lê o estado da sessão com gravação atômica: escreve um temporário e renomeia por cima.</summary>
public sealed class RepositorioSessao
{
    private static readonly JsonSerializerOptions Opcoes = new() { WriteIndented = true };
    private readonly string _caminho;
    private readonly Action? _aoMeioDaGravacao;

    /// <param name="aoMeioDaGravacao">Gancho de teste, chamado depois de escrever o temporário e antes de renomear.</param>
    public RepositorioSessao(string caminho, Action? aoMeioDaGravacao = null)
    {
        _caminho = caminho;
        _aoMeioDaGravacao = aoMeioDaGravacao;
    }

    public void Salvar(EstadoSessao estado)
    {
        var pasta = Path.GetDirectoryName(Path.GetFullPath(_caminho))!;
        Directory.CreateDirectory(pasta);
        var temporario = _caminho + ".tmp";
        using (var fluxo = new FileStream(temporario, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(fluxo, estado, Opcoes);
            fluxo.Flush(flushToDisk: true);
        }
        _aoMeioDaGravacao?.Invoke();
        File.Move(temporario, _caminho, overwrite: true); // troca atômica no mesmo volume
    }

    /// <summary>Devolve o estado salvo, ou null se nunca houve sessão. Arquivo ilegível lança <see cref="SessaoCorrompidaException"/>.</summary>
    public EstadoSessao? Carregar()
    {

        try
        {
            var estado = JsonSerializer.Deserialize<EstadoSessao>(File.ReadAllText(_caminho))
                         ?? throw new SessaoCorrompidaException("sessao.json vazio.");
            // JSON válido mas sem campos (ex.: {}) viraria datas padrão = sessão "encerrada" = bloqueio solto.
            if (estado.DuracaoSegundos is <= 0 or > 43200 || estado.InicioUtc == default ||
                estado.FimUtc - estado.InicioUtc != TimeSpan.FromSeconds(estado.DuracaoSegundos) ||
                estado.UltimoHorarioUtc < estado.InicioUtc || estado.UltimoHorarioUtc > estado.FimUtc)
                throw new SessaoCorrompidaException("sessao.json com campos ausentes ou incoerentes.");
            return estado;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        catch (JsonException e)
        {
            throw new SessaoCorrompidaException("sessao.json inválido.", e);
        }
    }
}

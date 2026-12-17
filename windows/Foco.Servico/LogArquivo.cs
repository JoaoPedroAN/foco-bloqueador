namespace Foco.Servico;

/// <summary>Log simples em arquivo (servico.log na pasta de dados), uma linha por evento. Nunca derruba o serviço.</summary>
public sealed class LogArquivo
{
    private readonly string _caminho;
    private readonly object _trava = new();
    public LogArquivo(string caminho) => _caminho = caminho;

    public void Escrever(string texto)
    {
        try
        {
            lock (_trava)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_caminho)!);
                if (File.Exists(_caminho) && new FileInfo(_caminho).Length > 1_000_000) File.Move(_caminho, _caminho + ".antigo", overwrite: true);
                File.AppendAllText(_caminho, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} {texto}{Environment.NewLine}");
            }
        }
        catch (Exception) { /* log falhou: segue sem log */ }
    }
}

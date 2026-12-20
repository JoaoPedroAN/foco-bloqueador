namespace Foco.Nucleo;

internal static class GravacaoAtomica
{
    public static void Salvar(string caminho, byte[] dados, Action? antesDaTroca)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(caminho))!);
        var temp = caminho + ".tmp";
        using (var fluxo = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            fluxo.Write(dados);
            fluxo.Flush(true);
        }
        try
        {
            antesDaTroca?.Invoke();
            File.Move(temp, caminho, true);
        }
        catch (IOException)
        {
            // Uma exceção depois do rename não significa que o estado antigo ficou no disco.
            if (File.Exists(temp) || !File.Exists(caminho) || !File.ReadAllBytes(caminho).AsSpan().SequenceEqual(dados)) throw;
        }
    }
}

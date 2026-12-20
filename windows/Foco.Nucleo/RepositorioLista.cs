namespace Foco.Nucleo;

/// <summary>lista.json existe mas não pôde ser lido.</summary>
public sealed class ListaCorrompidaException : Exception
{
    public ListaCorrompidaException(string mensagem, Exception? interna = null) : base(mensagem, interna) { }
}

/// <summary>Grava e lê a lista do usuário com gravação atômica (temporário + troca), como o sessao.json.</summary>
public sealed class RepositorioLista
{
    private readonly string _caminho;
    private readonly Action? _aoMeioDaGravacao;

    /// <param name="aoMeioDaGravacao">Gancho de teste: depois de escrever o temporário e antes de trocar.</param>
    public RepositorioLista(string caminho, Action? aoMeioDaGravacao = null)
    {
        _caminho = caminho;
        _aoMeioDaGravacao = aoMeioDaGravacao;
    }

    public string Caminho => _caminho;

    public void Salvar(ListaBloqueio lista)
    {
        GravacaoAtomica.Salvar(_caminho, System.Text.Encoding.UTF8.GetBytes(lista.ParaJson()), _aoMeioDaGravacao);
    }

    /// <summary>Lista salva, ou null se nunca houve. Arquivo ilegível ou inválido lança <see cref="ListaCorrompidaException"/>.</summary>
    public ListaBloqueio? Carregar()
    {
        if (!File.Exists(_caminho)) return null;
        try
        {
            var lista = ListaBloqueio.DeJson(File.ReadAllText(_caminho));
            var erros = lista.Validar();
            if (erros.Count > 0 || lista.Grupos.Count == 0) throw new ListaCorrompidaException("lista.json inválido: " + string.Join(" ", erros));
            return lista;
        }
        catch (System.Text.Json.JsonException e)
        {
            throw new ListaCorrompidaException("lista.json ilegível.", e);
        }
    }
}

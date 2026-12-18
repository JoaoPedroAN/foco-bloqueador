using Foco.Nucleo;
using Foco.Servico;

namespace Foco.Nucleo.Testes.Falsos;

public sealed class RegistroFalsoPoliticas : IRegistroPoliticas
{
    private readonly Dictionary<string, Dictionary<string, ValorRegistroPolitica>> _chaves = new(StringComparer.OrdinalIgnoreCase);

    public string? CaminhoQueFalha { get; set; }

    public string? CaminhoQueFalhaNaLeitura { get; set; }

    private void VerificarFalha(string caminho)
    {
        if (CaminhoQueFalha is not null && (string.Equals(caminho, CaminhoQueFalha, StringComparison.OrdinalIgnoreCase)
            || caminho.StartsWith(CaminhoQueFalha + @"\", StringComparison.OrdinalIgnoreCase)))
        {
            throw new UnauthorizedAccessException($"Falha simulada de acesso ao registro em {caminho}");
        }
    }

    public void SemearChave(string caminho)
    {
        var partes = caminho.Trim('\\').Split('\\');
        var acc = "";
        for (var i = 0; i < partes.Length; i++)
        {
            acc = i == 0 ? partes[i] : acc + "\\" + partes[i];
            if (!_chaves.ContainsKey(acc))
                _chaves[acc] = new Dictionary<string, ValorRegistroPolitica>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public bool ChaveExiste(string caminho) => _chaves.ContainsKey(caminho.Trim('\\'));

    public IReadOnlyList<string> GarantirChave(string caminho)
    {
        var c = caminho.Trim('\\');
        if (!RegistroWindowsPoliticas.CaminhoPermitidoParaChave(c))
            throw new InvalidOperationException($"Caminho fora do escopo: {caminho}");
        VerificarFalha(c);
        var partes = c.Split('\\');
        var criadas = new List<string>();
        var acc = "";
        for (var i = 0; i < partes.Length; i++)
        {
            acc = i == 0 ? partes[i] : acc + "\\" + partes[i];
            if (!_chaves.ContainsKey(acc))
            {
                _chaves[acc] = new Dictionary<string, ValorRegistroPolitica>(StringComparer.OrdinalIgnoreCase);
                if (i >= 2) criadas.Add(acc);
            }
        }
        return criadas;
    }

    public bool TentarRemoverChaveSeVazia(string caminho)
    {
        var c = caminho.Trim('\\');
        if (!RegistroWindowsPoliticas.CaminhoPermitidoParaChave(c))
            throw new InvalidOperationException($"Caminho fora do escopo: {caminho}");
        VerificarFalha(c);
        if (!_chaves.TryGetValue(c, out var vals)) return false;
        if (vals.Count > 0) return false;
        var temSubchave = _chaves.Keys.Any(k => k.StartsWith(c + @"\", StringComparison.OrdinalIgnoreCase));
        if (temSubchave) return false;
        _chaves.Remove(c);
        return true;
    }

    public IReadOnlyDictionary<string, ValorRegistroPolitica> LerValores(string caminho)
    {
        var c = caminho.Trim('\\');
        if (!RegistroWindowsPoliticas.CaminhoPermitidoParaValor(c))
            throw new InvalidOperationException($"Caminho fora do escopo: {caminho}");
        VerificarFalha(c);
        if (string.Equals(c, CaminhoQueFalhaNaLeitura, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException($"Falha simulada de leitura em {c}");
        return _chaves.TryGetValue(c, out var vals)
            ? new Dictionary<string, ValorRegistroPolitica>(vals, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, ValorRegistroPolitica>(StringComparer.OrdinalIgnoreCase);
    }

    public void DefinirValor(string caminho, string nomeValor, ValorRegistroPolitica valor)
    {
        var c = caminho.Trim('\\');
        if (!RegistroWindowsPoliticas.CaminhoPermitidoParaValor(c))
            throw new InvalidOperationException($"Caminho fora do escopo: {caminho}");
        VerificarFalha(c);
        if (!_chaves.ContainsKey(c)) SemearChave(c);
        _chaves[c][nomeValor] = valor;
    }

    public void RemoverValor(string caminho, string nomeValor)
    {
        var c = caminho.Trim('\\');
        if (!RegistroWindowsPoliticas.CaminhoPermitidoParaValor(c))
            throw new InvalidOperationException($"Caminho fora do escopo: {caminho}");
        VerificarFalha(c);
        if (_chaves.TryGetValue(c, out var vals))
            vals.Remove(nomeValor);
    }
}

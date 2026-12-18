namespace Foco.Nucleo.Dns;

/// <summary>
/// Cache leve em memória para respostas DNS upstream, respeitando TTL por relógio monotônico
/// e separando respostas pelo modo família (Cloudflare for Families vs padrão).
/// </summary>
public sealed class CacheDns
{
    private const int CapacidadeMaxima = 4096;
    private readonly IRelogioMonotonico _mono;
    private readonly object _trava = new();
    private readonly Dictionary<(string Nome, TipoRegistroDns Tipo, bool ModoFamilia), EntradaCache> _entradas = [];

    private sealed record EntradaCache(byte[] Pacote, TimeSpan ExpiraEm);

    public CacheDns(IRelogioMonotonico mono) => _mono = mono;

    public bool TentarObter(string nome, TipoRegistroDns tipo, bool modoFamilia, ushort novoId, out byte[] resposta)
    {
        resposta = [];
        var chave = (nome.Trim().TrimEnd('.').ToLowerInvariant(), tipo, modoFamilia);
        var agora = _mono.Agora;

        lock (_trava)
        {
            if (!_entradas.TryGetValue(chave, out var entrada))
                return false;

            var restante = entrada.ExpiraEm - agora;
            if (restante <= TimeSpan.Zero)
            {
                _entradas.Remove(chave);
                return false;
            }

            var ttlRestante = (uint)Math.Max(1, (int)Math.Ceiling(restante.TotalSeconds));
            resposta = PacoteDns.AlterarIdETtl(entrada.Pacote, novoId, ttlRestante);
            return true;
        }
    }

    public void Armazenar(string nome, TipoRegistroDns tipo, bool modoFamilia, ReadOnlySpan<byte> respostaPacote, uint ttlSegundos)
    {
        if (ttlSegundos == 0 || respostaPacote.Length < 12) return;
        var ttlLimitado = Math.Clamp(ttlSegundos, 1u, 3600u);
        var chave = (nome.Trim().TrimEnd('.').ToLowerInvariant(), tipo, modoFamilia);
        var agora = _mono.Agora;
        var expira = agora + TimeSpan.FromSeconds(ttlLimitado);

        lock (_trava)
        {
            if (_entradas.Count >= CapacidadeMaxima)
            {
                var expiradas = _entradas.Where(kv => kv.Value.ExpiraEm <= agora).Select(kv => kv.Key).ToList();
                foreach (var k in expiradas) _entradas.Remove(k);
                if (_entradas.Count >= CapacidadeMaxima) _entradas.Clear();
            }
            _entradas[chave] = new EntradaCache(respostaPacote.ToArray(), expira);
        }
    }

    public void Limpar()
    {
        lock (_trava) _entradas.Clear();
    }
}

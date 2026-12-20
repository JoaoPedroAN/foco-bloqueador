namespace Foco.Nucleo;

/// <summary>Resultado de editar a lista. Quando recusado, <see cref="Lista"/> é a lista anterior, intacta.</summary>
public sealed record ResultadoLista(bool Aceita, ListaBloqueio Lista, string? Mensagem, IReadOnlyList<ItemLista> Recusados);

/// <summary>
/// Regras R3/Q4: fora da sessão tudo pode; com sessão ativa só se pode ADICIONAR (vale na hora).
/// "Itens" incluem também as proteções do grupo Pornografia: categoria, lista externa e busca segura.
/// Remover, desligar grupo ou trocar um item ativo por outro é recusado.
/// </summary>
public sealed class ServicoLista
{
    private readonly TimeZoneInfo _fuso;
    public ServicoLista(TimeZoneInfo? fuso = null) => _fuso = fuso ?? TimeZoneInfo.Local;

    private static bool DesviaEssencial(ListaBloqueio lista) => lista.Grupos.SelectMany(g => g.Redirecionamentos)
        .Any(r => Dns.DominiosEssenciais.DesviaEssencial(r.De, r.Para));

    /// <summary>Adiciona um item válido, com ou sem sessão. Repetido não duplica.</summary>
    public ResultadoLista Adicionar(ListaBloqueio atual, ItemLista item, Sessao? sessao)
    {
        // Um ItemLista montado na marra (sem passar por ItemLista.Criar) não entra na lista.
        if (ItemLista.Criar(item.Tipo, item.Valor)?.Valor != item.Valor)
            return new(false, atual, "Item inválido.", []);
        if (item.Tipo == TipoItem.ProcessoWindows && ProcessosProtegidos.EhProtegidoNaLista(item.Valor))
            return new(false, atual, "Processo protegido pelo Windows ou pelo Foco.", [item]);
        if (item.Tipo == TipoItem.Dominio && Dns.DominiosEssenciais.Conflita(item.Valor))
            return new(false, atual, "Esse domínio inclui um serviço essencial de estudo ou comunicação.", [item]);
        var proxima = atual.ComItem(item);
        if (item.Tipo == TipoItem.Redirecionamento && DesviaEssencial(proxima))
            return new(false, atual, "Redirecionamento de serviço essencial recusado.", [item]);
        if (item.Tipo == TipoItem.Redirecionamento && proxima.Validar().Count > 0)
            return new(false, atual, "Já existe redirecionamento ativo para esse domínio.", []);
        return new(true, proxima, null, []);
    }

    /// <summary>
    /// Salva a lista inteira. Com sessão ativa, só aceita se a nova lista bloquear tudo o que a anterior bloqueava
    /// (nada removido, nada desligado). Lista inválida (itens não normalizados) é sempre recusada.
    /// </summary>
    public ResultadoLista Salvar(ListaBloqueio atual, ListaBloqueio nova, Sessao? sessao)
    {
        var erros = nova.Validar();
        if (DesviaEssencial(nova) || nova.Grupos.SelectMany(g => g.Dominios).Any(Dns.DominiosEssenciais.Conflita))
            return new(false, atual, "A lista bloquearia um serviço essencial de estudo ou comunicação.", []);
        if (erros.Count > 0) return new(false, atual, "Lista inválida: " + string.Join(" ", erros), []);
        // Validar na edição, sem considerar arquivos legados corrompidos durante a leitura.
        if (nova.Grupos.SelectMany(g => g.ProcessosWindows).Any(ProcessosProtegidos.EhProtegidoNaLista))
            return new(false, atual, "A lista contém um processo protegido.", []);
        if (sessao is { Ativa: true })
        {
            var perdidos = atual.ItensAtivos().Except(nova.ItensAtivos()).OrderBy(i => i.Tipo).ThenBy(i => i.Valor, StringComparer.Ordinal).ToList();
            if (perdidos.Count > 0)
            {
                var ate = TimeZoneInfo.ConvertTime(sessao.FimUtc, _fuso).ToString("HH:mm");
                return new(false, atual, $"Remoção travada até {ate}", perdidos);
            }
        }
        return new(true, nova, null, []);
    }
}

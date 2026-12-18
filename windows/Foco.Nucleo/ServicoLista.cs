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

    /// <summary>Adiciona um item: aceito sempre (com ou sem sessão). Repetido não duplica.</summary>
    public ResultadoLista Adicionar(ListaBloqueio atual, ItemLista item, Sessao? sessao)
    {
        // Um ItemLista montado na marra (sem passar por ItemLista.Criar) não entra na lista.
        if (ItemLista.Criar(item.Tipo, item.Valor)?.Valor != item.Valor)
            return new(false, atual, "Item inválido.", []);
        var proxima = atual.ComItem(item);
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
        if (erros.Count > 0) return new(false, atual, "Lista inválida: " + string.Join(" ", erros), []);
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

package br.foco.bloqueador.nucleo

import java.time.ZoneId
import java.time.format.DateTimeFormatter

/** Resultado de editar a lista. Quando recusado, [lista] é a lista anterior, intacta. */
data class ResultadoLista(val aceita: Boolean, val lista: ListaBloqueio, val mensagem: String?, val recusados: List<ItemLista>)

/**
 * Regras R3/Q4: fora da sessão tudo pode; com sessão ativa só se pode ADICIONAR (vale na hora).
 * "Itens" incluem também as proteções do grupo Pornografia: categoria, lista externa e busca segura.
 * Remover, desligar grupo ou trocar um item ativo por outro é recusado.
 */
class ServicoLista(private val fuso: ZoneId = ZoneId.systemDefault()) {

    /** Adiciona um item: aceito sempre (com ou sem sessão). Repetido não duplica. */
    fun adicionar(atual: ListaBloqueio, item: ItemLista, sessao: Sessao?): ResultadoLista {
        // Um ItemLista montado na marra (sem passar por ItemLista.criar) não entra na lista.
        if (ItemLista.criar(item.tipo, item.valor)?.valor != item.valor) return ResultadoLista(false, atual, "Item inválido.", emptyList())
        return ResultadoLista(true, atual.comItem(item), null, emptyList())
    }

    /**
     * Salva a lista inteira. Com sessão ativa, só aceita se a nova lista bloquear tudo o que a anterior bloqueava
     * (nada removido, nada desligado). Lista inválida (itens não normalizados) é sempre recusada.
     */
    fun salvar(atual: ListaBloqueio, nova: ListaBloqueio, sessao: Sessao?): ResultadoLista {
        val erros = nova.validar()
        if (erros.isNotEmpty()) return ResultadoLista(false, atual, "Lista inválida: " + erros.joinToString(" "), emptyList())
        if (sessao != null && sessao.ativa) {
            val perdidos = (atual.itensAtivos() - nova.itensAtivos()).sortedWith(compareBy({ it.tipo }, { it.valor }))
            if (perdidos.isNotEmpty()) {
                val ate = DateTimeFormatter.ofPattern("HH:mm").format(sessao.fimUtc.atZone(fuso))
                return ResultadoLista(false, atual, "Remoção travada até $ate", perdidos)
            }
        }
        return ResultadoLista(true, nova, null, emptyList())
    }
}

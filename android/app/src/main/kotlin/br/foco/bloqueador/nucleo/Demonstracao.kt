package br.foco.bloqueador.nucleo

import java.time.Duration
import java.time.ZoneId

/** Roteiro curto que usa o motor de verdade (sessão + lista); mostrado na tela do build dev para o print do A01. */
object Demonstracao {
    fun executar(relogios: Relogios, listaInicial: ListaBloqueio, limites: Limites, fuso: ZoneId): List<String> {
        val linhas = mutableListOf<String>()
        val r = Sessao.iniciar(Duration.ofMinutes(5), relogios, limites)
        val sessao = r.sessao
        if (sessao == null) return listOf("Sessão recusada: ${r.motivo?.paraTexto()}")
        val total = sessao.tempoRestante.seconds
        linhas += "Sessão iniciada: restam %d:%02d".format(total / 60, total % 60)

        val dominio = listaInicial.itensAtivos().first { it.tipo == TipoItem.DOMINIO }.valor
        linhas += "${listaInicial.itensAtivos().size} itens ativos na lista (${if (limites == Limites.Dev) "lista de teste" else "lista padrão"})"
        linhas += "$dominio bloqueado? " + if (listaInicial.bloqueia("www.$dominio")) "sim" else "não"

        val servico = ServicoLista(fuso)
        val adicionado = servico.adicionar(listaInicial, ItemLista.criar(TipoItem.DOMINIO, "exemplo.com")!!, sessao)
        linhas += "Adicionar exemplo.com na sessão: " + if (adicionado.aceita) "aceito, bloqueia na hora" else "recusado"

        val remocao = servico.salvar(adicionado.lista, adicionado.lista.semDominio(dominio), sessao)
        linhas += "Remover $dominio na sessão: " + if (remocao.aceita) "aceito (ERRO)" else "recusado — ${remocao.mensagem}"
        return linhas
    }
}

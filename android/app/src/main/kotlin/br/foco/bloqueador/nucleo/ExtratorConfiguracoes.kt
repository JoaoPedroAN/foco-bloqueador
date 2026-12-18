package br.foco.bloqueador.nucleo

/** Visão mínima e pura de um nó de interface para decidir bloqueio de Configurações sem depender do framework Android. */
interface NoTela {
    val texto: String?
    val viewId: String
    val paneTitle: String?
    val visivel: Boolean
    val senha: Boolean
    val editavel: Boolean
    val clicavel: Boolean
    val ehCabecalho: Boolean
    val ehColecao: Boolean
    val quantidadeFilhos: Int
    fun filho(indice: Int): NoTela?
}

/**
 * Extrai estritamente o título real da página e a identidade do app no cabeçalho,
 * evitando falsos positivos com `paneTitle` arbitrário, subtítulos ou textos secundários.
 */
class ExtratorConfiguracoes(private val decisor: DecisorDeConfiguracoes) {
    private data class ItemNo(
        val no: NoTela,
        val ehRaiz: Boolean,
        val naBarra: Boolean,
        val emColecao: Boolean,
        val emControleInterativo: Boolean,
    )

    fun telaSensivel(
        ativa: () -> Boolean,
        pacote: String,
        componente: String?,
        tituloDoEvento: String?,
        raiz: NoTela,
    ): Boolean = telaSensivel(ativa, pacote, componente, tituloDoEvento) { raiz }

    fun telaSensivel(
        ativa: () -> Boolean,
        pacote: String,
        componente: String?,
        tituloDoEvento: String?,
        obterRaiz: () -> NoTela?,
    ): Boolean {
        if (!ativa() || !DecisorDeConfiguracoes.reconhecePacote(pacote)) {
            return false
        }
        val raiz = obterRaiz() ?: return false
        if (!ativa()) {
            return false
        }

        val titulos = linkedSetOf<String?>()
        tituloDoEvento?.trim()?.takeIf { it.isNotEmpty() }?.let(titulos::add)

        val identidades = mutableSetOf<String>()
        var identidadeCompose: String? = null
        var temTituloXml = false
        var tituloCompose: String? = null
        var noTituloCompose: NoTela? = null

        val pilha = ArrayDeque<ItemNo>()
        pilha.addLast(ItemNo(raiz, ehRaiz = true, naBarra = false, emColecao = false, emControleInterativo = false))
        var restantes = LIMITE_NOS
        while (pilha.isNotEmpty() && restantes-- > 0 && ativa()) {
            val item = pilha.removeLast()
            val no = item.no
            if (!no.visivel || no.senha || no.editavel) continue

            val id = no.viewId
            val naBarra = item.naBarra || id in BARRAS
            val emColecao = item.emColecao || no.ehColecao
            val emInterativo = item.emControleInterativo || no.clicavel
            val texto = no.texto?.trim()?.takeIf { it.isNotEmpty() }

            if (item.ehRaiz || naBarra) {
                no.paneTitle?.trim()?.takeIf { it.isNotEmpty() }?.let(titulos::add)
            }
            val ehTextoDeBarraXml = (naBarra && !emInterativo && !emColecao) || id in TITULOS
            if (ehTextoDeBarraXml && texto != null) {
                temTituloXml = true
                titulos.add(texto)
            } else if (!temTituloXml && !ehTextoDeBarraXml && tituloCompose == null && id.isEmpty() && !emColecao && !emInterativo && texto != null) {
                tituloCompose = texto
                noTituloCompose = no
            }

            if (texto != null && id in IDENTIDADE) {
                identidades.add(texto)
            } else if (identidadeCompose == null && no !== noTituloCompose &&
                (temTituloXml || noTituloCompose != null) && !emInterativo && !naBarra && id.isEmpty()
            ) {
                identidadeCompose = texto
            }

            val limiteFilhos = minOf(no.quantidadeFilhos, restantes - pilha.size)
            for (i in limiteFilhos - 1 downTo 0) {
                no.filho(i)?.let {
                    pilha.addLast(ItemNo(it, ehRaiz = false, naBarra = naBarra, emColecao = emColecao, emControleInterativo = emInterativo))
                }
            }
        }

        if (!ativa()) {
            return false
        }

        if (!temTituloXml) {
            tituloCompose?.let(titulos::add)
        }
        if (identidades.isEmpty()) {
            identidadeCompose?.let(identidades::add)
        }

        val candidatos = titulos.toList() + null
        return candidatos.any { decisor.bloquear(ativa(), pacote, componente, it, identidades) }
    }
    companion object {
        private const val LIMITE_NOS = 180
        private val BARRAS = setOf("action_bar", "toolbar", "collapsing_toolbar", "collapsing_toolbar_layout")
        private val TITULOS = setOf("action_bar_title", "alertTitle", "collapsing_toolbar_title", "app_bar_title")
        private val IDENTIDADE = setOf("entity_header_title", "app_name", "application_name", "header_label")
    }
}

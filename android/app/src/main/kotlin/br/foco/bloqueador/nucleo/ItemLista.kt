package br.foco.bloqueador.nucleo

enum class TipoItem { DOMINIO, PROCESSO_WINDOWS, PACOTE_ANDROID, CATEGORIA, LISTA_EXTERNA, REDIRECIONAMENTO }

/** Um item da lista, já normalizado. Crie com [criar]. */
data class ItemLista(val tipo: TipoItem, val valor: String) {
    companion object {
        private val nomeProcesso = Regex("^[a-z0-9 _\\-.()]+\\.exe$")
        private val nomePacote = Regex("^[A-Za-z][A-Za-z0-9_]*(\\.[A-Za-z][A-Za-z0-9_]*)+$")
        private val identificador = Regex("^[a-z0-9][a-z0-9\\-]{0,62}$")

        /** Valor do item de redirecionamento: "de=>para" (ex.: "www.google.com=>forcesafesearch.google.com"). */
        fun valorRedirecionamento(de: String, para: String) = "$de=>$para"

        /** Normaliza e valida. Devolve null se o texto não serve para o tipo. */
        fun criar(tipo: TipoItem, texto: String?): ItemLista? {
            if (texto.isNullOrBlank()) return null
            return when (tipo) {
                TipoItem.DOMINIO -> Dominios.normalizar(texto)?.let { ItemLista(tipo, it) }
                TipoItem.PROCESSO_WINDOWS -> {
                    var nome = texto.trim()
                    nome = nome.substring(nome.lastIndexOfAny(charArrayOf('\\', '/')) + 1).trim().lowercase()
                    if (nome.isEmpty()) return null
                    if (!nome.contains('.')) nome += ".exe" // "telegram" ⇒ "telegram.exe"
                    if (nomeProcesso.matches(nome)) ItemLista(tipo, nome) else null
                }
                TipoItem.CATEGORIA, TipoItem.LISTA_EXTERNA -> {
                    val id = texto.trim().lowercase()
                    if (identificador.matches(id)) ItemLista(tipo, id) else null
                }
                TipoItem.REDIRECIONAMENTO -> {
                    val partes = texto.trim().lowercase().split("=>")
                    if (partes.size != 2) return null
                    val de = partes[0].trim()
                    val para = partes[1].trim()
                    // Mantém o "www." de origem (é ele que se redireciona); só confere que são domínios válidos.
                    if (Dominios.normalizar(de) == null || Dominios.normalizar(para) == null || de.contains(' ') || para.contains(' ')) null
                    else ItemLista(tipo, valorRedirecionamento(de, para))
                }
                TipoItem.PACOTE_ANDROID -> {
                    val pacote = texto.trim()
                    if (nomePacote.matches(pacote)) ItemLista(tipo, pacote) else null // Android diferencia maiúsculas
                }
            }
        }
    }
}

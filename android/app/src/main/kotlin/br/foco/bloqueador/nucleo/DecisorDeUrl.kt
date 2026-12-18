package br.foco.bloqueador.nucleo

object Navegadores {
    fun idsDaBarra(pacote: String?): List<String> = emptyList()
}

object UrlDaBarra {
    fun host(texto: String?): String? = null
}

class DecisorDeUrl(
    private val controle: ControleSessao,
    private val agoraMs: () -> Long,
) {
    fun deveBloquear(pacote: String, texto: String?): Boolean = false
}

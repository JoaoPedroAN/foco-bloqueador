package br.foco.bloqueador.nucleo

/** IDs da barra de endereço por pacote. Atualizar aqui se o navegador alterar a interface. */
object Navegadores {
    internal fun barraCompose(pacote: String?, id: String?): Boolean =
        pacote == "org.mozilla.firefox" && id == "ADDRESSBAR_URL_BOX"

    internal fun enderecoFirefox(descricao: String?): String? =
        descricao?.trim()?.removeSuffix(". Search or enter address")

    private val tabela = mapOf(
        "com.android.chrome" to listOf("url_bar"),
        "com.chrome.beta" to listOf("url_bar"),
        "com.chrome.dev" to listOf("url_bar"),
        "com.chrome.canary" to listOf("url_bar"),
        "com.sec.android.app.sbrowser" to listOf("location_bar_url_text", "location_bar_edit_text"),
        "org.mozilla.firefox" to listOf("mozac_browser_toolbar_url_view", "composable_toolbar"),
        "com.microsoft.emmx" to listOf("url_bar"),
        "com.brave.browser" to listOf("url_bar"),
    ).mapValues { (pacote, ids) -> ids.map { "$pacote:id/$it" } }

    fun idsDaBarra(pacote: String?): List<String> = pacote?.let { tabela[it] }.orEmpty()
}

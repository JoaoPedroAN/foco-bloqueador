package br.foco.bloqueador.nucleo

/** Extrai apenas o domínio da autoridade de um endereço web exibido na barra. */
object UrlDaBarra {
    fun host(texto: String?): String? {
        val endereco = texto?.trim()?.takeIf { it.isNotEmpty() } ?: return null
        if (endereco.any { it.isISOControl() || it == '\\' }) return null

        val tamanhoEsquema = when {
            endereco.startsWith("https://", ignoreCase = true) -> 8
            endereco.startsWith("http://", ignoreCase = true) -> 7
            else -> 0
        }
        // Com espaços e sem esquema, o texto também pode ser uma busca digitada.
        if (tamanhoEsquema == 0 && endereco.any { it.isWhitespace() }) return null
        val separador = endereco.indexOfAny(charArrayOf('/', '?', '#'), tamanhoEsquema)
        val autoridade = endereco.substring(tamanhoEsquema, if (separador < 0) endereco.length else separador)
        if (autoridade.isEmpty() || autoridade.any { it.isWhitespace() }) return null

        val arroba = autoridade.indexOf('@')
        if (arroba >= 0 && (tamanhoEsquema == 0 || arroba != autoridade.lastIndexOf('@'))) return null
        val hostEPorta = autoridade.substring(arroba + 1)
        val host = hostEPorta.substringBefore(':')
        if (host.startsWith('.') || host.startsWith("*.") || host.endsWith("..")) return null
        if (hostEPorta.length != host.length) {
            val porta = hostEPorta.substring(host.length + 1)
            if (porta.length !in 1..5 || porta.any { it !in '0'..'9' } || porta.toInt() > 65535) return null
        }
        return Dominios.normalizar(host)
    }
}

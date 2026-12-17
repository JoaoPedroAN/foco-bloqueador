package br.foco.bloqueador.nucleo

import java.net.IDN

/** Normalização e validação de domínios digitados pelo usuário (porte de `Dominios.cs`). */
object Dominios {
    private val esquema = Regex("^[a-z][a-z0-9+.\\-]*://")
    private val rotulo = Regex("^[a-z0-9]([a-z0-9\\-]{0,61}[a-z0-9])?$")
    private val porta = Regex(":\\d{1,5}$")
    private val tld = Regex("^([a-z]{2,63}|xn--[a-z0-9\\-]{1,59})$")

    /**
     * "https://www.Instagram.com/" ⇒ "instagram.com". Tira esquema, usuário:senha, porta, caminho, "www.",
     * "*." e pontos das pontas; converte acentos (IDN) para punycode. Devolve null para lixo, IP, "localhost" etc.
     */
    fun normalizar(entrada: String?): String? {
        if (entrada.isNullOrBlank()) return null
        var s = entrada.trim().lowercase()
        s = esquema.replace(s, "")
        val fim = s.indexOfAny(charArrayOf('/', '?', '#'))
        if (fim >= 0) s = s.substring(0, fim)
        val arroba = s.lastIndexOf('@')
        if (arroba >= 0) s = s.substring(arroba + 1)
        s = porta.replace(s, "")
        if (s.startsWith("*.")) s = s.substring(2)
        s = s.trim('.')
        if (s.startsWith("www.") && s.indexOf('.', 4) > 0) s = s.substring(4)
        if (s.isEmpty() || s.any { it.isWhitespace() }) return null
        s = try {
            IDN.toASCII(s, IDN.ALLOW_UNASSIGNED)
        } catch (_: IllegalArgumentException) {
            return null
        }
        s = s.lowercase()
        if (s.length > 253) return null
        val rotulos = s.split('.')
        if (rotulos.size < 2) return null
        if (!rotulos.all { rotulo.matches(it) }) return null
        return if (tld.matches(rotulos.last())) s else null
    }
}

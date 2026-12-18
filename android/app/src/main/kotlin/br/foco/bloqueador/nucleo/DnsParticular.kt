package br.foco.bloqueador.nucleo

/** Detecta e orienta sobre DNS particular estrito, incompatível com VPN local apenas de DNS no Android. */
object DnsParticular {
    fun servidorEstrito(ativo: Boolean, servidor: String?): String? =
        if (ativo && !servidor.isNullOrBlank()) servidor.trim() else null

    fun avisoEstrito(servidor: String?): String? =
        servidor?.trim()?.takeIf { it.isNotEmpty() }?.let {
            "DNS particular estrito ativo ($it): o Android bloqueia todo o DNS na VPN local (PrivateDnsBroken). " +
                "Altere DNS particular para Automático ou Desativado antes da sessão."
        }
}

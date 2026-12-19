package br.foco.bloqueador.nucleo

/** Consulta a lista em vigor a cada decisão e suprime eventos repetidos do mesmo bloqueio. */
class DecisorDeUrl(
    private val controle: ControleSessao,
    private val agoraMs: () -> Long,
) {
    private data class UltimoBloqueio(val host: String, val quandoMs: Long)

    var navegadorAtivo: String? = null
        private set
    private var ultimoBloqueio: UltimoBloqueio? = null

    /** Uma mudança de pacote em primeiro plano encerra a visita anterior. */
    fun aoMudarJanela(pacote: String?) {
        if (pacote == navegadorAtivo) return
        navegadorAtivo = pacote?.takeIf { Navegadores.idsDaBarra(it).isNotEmpty() }
        ultimoBloqueio = null
    }

    fun deveBloquear(pacote: String, texto: String?): Boolean {
        if (pacote != navegadorAtivo || !controle.bloqueioAtivo) return false
        val host = UrlDaBarra.host(texto) ?: return false
        if (!controle.lista().bloqueia(host)) {
            // Um host livre confirmado encerra a visita, ao contrário de uma barra ausente.
            ultimoBloqueio = null
            return false
        }

        val agora = agoraMs()
        val ultimo = ultimoBloqueio
        if (ultimo != null && ultimo.host == host && agora - ultimo.quandoMs in 0 until 750L) return false
        ultimoBloqueio = UltimoBloqueio(host, agora)
        return true
    }
}

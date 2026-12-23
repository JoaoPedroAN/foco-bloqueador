package br.foco.bloqueador.nucleo

/**
 * Consulta a lista em vigor a cada decisão e suprime eventos repetidos do mesmo bloqueio.
 * Camada 4 + Emenda 1: pornografia explícita (`ehDominioPornografia`) bloqueia SEMPRE (mesmo com cota ou DoH);
 * `google.com`/`bing.com` (SafeSearch) NÃO entram em `ehDominioPornografia`.
 */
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

    fun deveBloquear(pacote: String, texto: String?): Boolean =
        verificarBloqueio(pacote, texto, ignorarDeduplicacao = false) != null

    /** Retorna o domínio bloqueado quando deve cobrir a tela, ou null se permitido/suprimido. */
    fun verificarBloqueio(pacote: String, texto: String?, ignorarDeduplicacao: Boolean = false): String? {
        if (pacote != navegadorAtivo || !controle.bloqueioAtivo) return null
        val host = UrlDaBarra.host(texto) ?: return null
        val pornoExternos = controle.dominiosPornoExternosAtuais()
        val ehPorno = ClassificadorPornografia.ehDominioPornografia(host, pornoExternos)
        val bloqueado = ehPorno ||
            (controle.lista().bloqueia(host) && !controle.excecoesCotaAtivas().permiteDominio(host, pornoExternos))
        if (!bloqueado) {
            // Um host livre confirmado encerra a visita, ao contrário de uma barra ausente.
            ultimoBloqueio = null
            return null
        }

        val agora = agoraMs()
        val ultimo = ultimoBloqueio
        if (!ignorarDeduplicacao && ultimo != null && ultimo.host == host && agora - ultimo.quandoMs in 0 until 750L) {
            return null
        }
        ultimoBloqueio = UltimoBloqueio(host, agora)
        return host
    }
}

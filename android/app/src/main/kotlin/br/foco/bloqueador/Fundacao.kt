package br.foco.bloqueador

/** Constantes da fundação: títulos, pacotes e limites de sessão por ambiente (PLANO 3.3). */
object Fundacao {
    const val TITULO = "Foco"
    const val PACOTE_PRODUCAO = "br.foco.bloqueador"
    const val PACOTE_DEV = "br.foco.bloqueador.dev"

    /** Duração mínima da sessão, em minutos (dev: 1; produção: 5). */
    val sessaoMinimaMin: Int get() = BuildConfig.SESSAO_MINIMA_MIN

    /** Duração máxima da sessão, em minutos (dev: 5; produção: 12 h). */
    val sessaoMaximaMin: Int get() = BuildConfig.SESSAO_MAXIMA_MIN
}

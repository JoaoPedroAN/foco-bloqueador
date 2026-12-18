package br.foco.bloqueador.nucleo

object RestauracaoAndroid {
    private val acoes = setOf(
        "android.intent.action.BOOT_COMPLETED",
        "android.intent.action.QUICKBOOT_POWERON",
        "com.htc.intent.action.QUICKBOOT_POWERON",
    )

    fun deveRestaurar(acao: String?, ativa: Boolean) = ativa && acao != null && acao in acoes

    fun avisoAoRemoverAdmin(ativa: Boolean): String? =
        if (ativa) "Há uma sessão de foco em andamento. Aguarde o horário de término." else null
}

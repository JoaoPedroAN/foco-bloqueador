package br.foco.bloqueador

internal inline fun lerConsultas(
    ativo: () -> Boolean, ler: () -> Int, receber: (Int) -> Unit,
    erro: (Exception) -> Unit, interrompido: () -> Unit,
) {
    try {
        while (ativo()) {
            val n = ler()
            // O descritor pode ter sido fechado enquanto a leitura estava bloqueada.
            if (n < 0 || !ativo()) break
            if (n > 0) receber(n)
        }
    } catch (e: Exception) {
        if (ativo()) erro(e)
    } finally {
        if (ativo()) interrompido()
    }
}

internal enum class ResultadoAgenda { OCIOSA, SOLICITADA, REPETIR, FALHA }

internal fun falhaAgenda(tentativa: Int) =
    if (tentativa < 2) ResultadoAgenda.REPETIR else ResultadoAgenda.FALHA

internal fun solicitarJanela(ativa: Boolean, tentativa: Int, erro: (Exception) -> Unit, iniciar: () -> Unit): ResultadoAgenda {
    if (!ativa) return ResultadoAgenda.OCIOSA
    try {
        iniciar()
    } catch (e: Exception) {
        erro(e)
        return falhaAgenda(tentativa)
    }
    return ResultadoAgenda.SOLICITADA
}

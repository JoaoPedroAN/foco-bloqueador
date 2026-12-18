package br.foco.bloqueador

import java.io.InputStream

internal object LeituraTunel {
    // Injeção em memória exclusiva do DEV, sem intent ou interface externa.
    val proxima = java.util.concurrent.atomic.AtomicReference<(() -> Int)?>(null)
    fun ler(entrada: InputStream, dados: ByteArray) =
        proxima.getAndSet(null)?.invoke() ?: entrada.read(dados)
}

package br.foco.bloqueador

import java.io.InputStream

internal object LeituraTunel {
    fun ler(entrada: InputStream, dados: ByteArray) = entrada.read(dados)
}

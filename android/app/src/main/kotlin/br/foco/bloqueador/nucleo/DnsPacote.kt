package br.foco.bloqueador.nucleo

/** Uma consulta DNS (só a primeira pergunta importa). */
data class ConsultaDns(val id: Int, val nome: String, val tipo: Int, val fimDaPergunta: Int)

/** Leitura e montagem mínima de mensagens DNS (RFC 1035), pura e testada na JVM. */
object DnsPacote {
    private const val TAMANHO_CABECALHO = 12

    /** Lê a pergunta de uma consulta. Devolve null para qualquer coisa que não seja uma consulta bem formada de 1 pergunta. */
    fun analisar(p: ByteArray): ConsultaDns? {
        if (p.size < TAMANHO_CABECALHO + 5) return null
        val flags = u16(p, 2)
        if (flags and 0x8000 != 0) return null // é resposta, não consulta
        if (u16(p, 4) != 1) return null // exatamente 1 pergunta
        var i = TAMANHO_CABECALHO
        val rotulos = mutableListOf<String>()
        var total = 0
        while (true) {
            if (i >= p.size) return null
            val tam = p[i].toInt() and 0xFF
            if (tam == 0) { i++; break }
            if (tam and 0xC0 != 0) return null // compressão não aparece em perguntas de consulta
            if (i + 1 + tam > p.size) return null
            total += tam + 1
            if (total > 255) return null
            rotulos += String(p, i + 1, tam, Charsets.ISO_8859_1).lowercase()
            i += 1 + tam
        }
        if (rotulos.isEmpty() || i + 4 > p.size) return null
        return ConsultaDns(u16(p, 0), rotulos.joinToString("."), u16(p, i), i + 4)
    }

    /** Resposta "esse domínio não existe" (NXDOMAIN): mesmo id, pergunta repetida, sem respostas. */
    fun respostaNaoExiste(consulta: ByteArray): ByteArray {
        val c = analisar(consulta) ?: error("consulta DNS inválida")
        val r = consulta.copyOf(c.fimDaPergunta)
        val flagsConsulta = u16(consulta, 2)
        val flags = 0x8000 or (flagsConsulta and 0x7900) or 0x0080 or 0x0003 // QR, opcode+RD copiados, RA, NXDOMAIN
        r[2] = (flags shr 8).toByte(); r[3] = flags.toByte()
        for (k in 6..11) r[k] = 0 // sem respostas, autoridade nem adicionais
        return r
    }

    private fun u16(b: ByteArray, i: Int) = ((b[i].toInt() and 0xFF) shl 8) or (b[i + 1].toInt() and 0xFF)
}

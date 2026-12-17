package br.foco.bloqueador.nucleo

/** Um datagrama UDP dentro de um pacote IPv4. */
class UdpIpv4(val origem: ByteArray, val portaOrigem: Int, val destino: ByteArray, val portaDestino: Int, val dados: ByteArray)

/** Leitura e montagem de pacotes IPv4+UDP (o que chega da interface virtual da VPN), pura e testada na JVM. */
object PacoteIp {
    fun lerUdp(b: ByteArray, tamanho: Int = b.size): UdpIpv4? {
        if (tamanho < 28 || tamanho > b.size) return null
        if (b[0].toInt() shr 4 != 4) return null
        val ihl = (b[0].toInt() and 0x0F) * 4
        if (ihl < 20 || tamanho < ihl + 8) return null
        if (b[9].toInt() != 17) return null
        val total = u16(b, 2)
        val fim = if (total in (ihl + 8)..tamanho) total else tamanho
        // Fragmentos não são tratados (consulta DNS cabe em um pacote).
        if (u16(b, 6) and 0x3FFF != 0) return null
        val lenUdp = u16(b, ihl + 4)
        if (lenUdp < 8 || ihl + lenUdp > fim) return null
        return UdpIpv4(
            b.copyOfRange(12, 16), u16(b, ihl), b.copyOfRange(16, 20), u16(b, ihl + 2),
            b.copyOfRange(ihl + 8, ihl + lenUdp),
        )
    }

    fun montarUdp(origem: ByteArray, portaOrigem: Int, destino: ByteArray, portaDestino: Int, dados: ByteArray): ByteArray {
        val lenUdp = 8 + dados.size
        val total = 20 + lenUdp
        val p = ByteArray(total)
        p[0] = 0x45; p[2] = (total shr 8).toByte(); p[3] = total.toByte()
        p[6] = 0x40 // não fragmentar
        p[8] = 64; p[9] = 17
        System.arraycopy(origem, 0, p, 12, 4); System.arraycopy(destino, 0, p, 16, 4)
        set16(p, 10, complemento(p, 0, 20))
        set16(p, 20, portaOrigem); set16(p, 22, portaDestino); set16(p, 24, lenUdp)
        System.arraycopy(dados, 0, p, 28, dados.size)
        // Soma de verificação do UDP (pseudo-cabeçalho + segmento).
        val pseudo = ByteArray(12 + lenUdp)
        System.arraycopy(p, 12, pseudo, 0, 8); pseudo[9] = 17; set16(pseudo, 10, lenUdp)
        System.arraycopy(p, 20, pseudo, 12, lenUdp)
        var soma = complemento(pseudo, 0, pseudo.size)
        if (soma == 0) soma = 0xFFFF
        set16(p, 26, soma)
        return p
    }

    /** Complemento de um da soma em 16 bits (RFC 1071). */
    private fun complemento(b: ByteArray, de: Int, ate: Int): Int {
        var soma = 0L
        var i = de
        while (i + 1 < ate) { soma += u16(b, i); i += 2 }
        if (i < ate) soma += (b[i].toInt() and 0xFF) shl 8
        while (soma shr 16 != 0L) soma = (soma and 0xFFFF) + (soma shr 16)
        return (soma.inv() and 0xFFFF).toInt()
    }

    private fun u16(b: ByteArray, i: Int) = ((b[i].toInt() and 0xFF) shl 8) or (b[i + 1].toInt() and 0xFF)
    private fun set16(b: ByteArray, i: Int, v: Int) { b[i] = (v shr 8).toByte(); b[i + 1] = v.toByte() }
}

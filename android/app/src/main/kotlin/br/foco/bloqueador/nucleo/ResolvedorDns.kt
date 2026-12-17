package br.foco.bloqueador.nucleo

/** O que fazer com um pacote vindo da interface virtual. */
sealed interface Decisao {
    /** Não é uma consulta para o DNS virtual: descartar. */
    data object Ignorar : Decisao

    /** Domínio bloqueado: devolver este pacote de resposta (NXDOMAIN) direto à interface. */
    class Responder(val pacote: ByteArray) : Decisao

    /** Domínio livre: repassar [consulta] ao DNS de verdade e embrulhar a resposta com [ResolvedorDns.embrulharResposta]. */
    class Encaminhar(val consulta: UdpIpv4) : Decisao
}

/** O coração da VPN de DNS, sem Android: decide por pacote e é testado na JVM. */
class ResolvedorDns(private val dnsVirtual: ByteArray) {

    fun decidir(pacote: ByteArray, tamanho: Int, lista: ListaBloqueio): Decisao {
        val udp = PacoteIp.lerUdp(pacote, tamanho) ?: return Decisao.Ignorar
        if (udp.portaDestino != 53 || !udp.destino.contentEquals(dnsVirtual)) return Decisao.Ignorar
        val consulta = DnsPacote.analisar(udp.dados) ?: return Decisao.Ignorar
        if (lista.bloqueia(consulta.nome)) return Decisao.Responder(embrulharResposta(udp, DnsPacote.respostaNaoExiste(udp.dados)))
        return Decisao.Encaminhar(udp)
    }

    /** Monta o pacote de volta ao app que perguntou (origem e destino trocados). */
    fun embrulharResposta(consulta: UdpIpv4, respostaDns: ByteArray): ByteArray =
        PacoteIp.montarUdp(consulta.destino, consulta.portaDestino, consulta.origem, consulta.portaOrigem, respostaDns)
}

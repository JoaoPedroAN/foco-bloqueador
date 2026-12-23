package br.foco.bloqueador.nucleo

import java.io.ByteArrayOutputStream
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** Monta uma consulta DNS de verdade (como o Android envia): cabeçalho + 1 pergunta, opcionalmente com EDNS. */
internal fun consultaDns(nome: String, tipo: Int = 1, id: Int = 0x1234, edns: Boolean = false): ByteArray {
    val o = ByteArrayOutputStream()
    fun u16(v: Int) { o.write(v shr 8 and 0xFF); o.write(v and 0xFF) }
    u16(id); u16(0x0100); u16(1); u16(0); u16(0); u16(if (edns) 1 else 0)
    for (r in nome.split('.')) { o.write(r.length); o.write(r.toByteArray()) }
    o.write(0); u16(tipo); u16(1)
    if (edns) { o.write(0); u16(41); u16(4096); u16(0); u16(0); u16(0) }
    return o.toByteArray()
}

internal fun somaInternet(b: ByteArray, de: Int, ate: Int): Int {
    var soma = 0L
    var i = de
    while (i + 1 < ate) { soma += ((b[i].toInt() and 0xFF) shl 8) or (b[i + 1].toInt() and 0xFF); i += 2 }
    if (i < ate) soma += (b[i].toInt() and 0xFF) shl 8
    while (soma shr 16 != 0L) soma = (soma and 0xFFFF) + (soma shr 16)
    return soma.toInt()
}

class DnsPacoteTeste {
    @Test
    fun analisaNomeTipoEId() {
        val c = DnsPacote.analisar(consultaDns("WWW.Instagram.com", tipo = 28, id = 0xBEEF))!!
        assertEquals("www.instagram.com", c.nome)
        assertEquals(28, c.tipo)
        assertEquals(0xBEEF, c.id)
    }

    @Test
    fun lixoENuloENaoQuebra() {
        assertNull(DnsPacote.analisar(ByteArray(0)))
        assertNull(DnsPacote.analisar(ByteArray(5)))
        assertNull(DnsPacote.analisar(ByteArray(40) { 0x7F }))
        val semPergunta = consultaDns("a.com").also { it[5] = 0 }
        assertNull(DnsPacote.analisar(semPergunta))
        val cortada = consultaDns("instagram.com").copyOf(16)
        assertNull(DnsPacote.analisar(cortada))
    }

    @Test
    fun respostaNaoExisteTemMesmoIdRcode3EPerguntaIntacta() {
        val q = consultaDns("instagram.com", tipo = 1, id = 0xA1B2, edns = true)
        val r = DnsPacote.respostaNaoExiste(q)
        assertEquals(0xA1, r[0].toInt() and 0xFF); assertEquals(0xB2, r[1].toInt() and 0xFF)
        val flags = ((r[2].toInt() and 0xFF) shl 8) or (r[3].toInt() and 0xFF)
        assertTrue("QR (resposta)", flags and 0x8000 != 0)
        assertTrue("RD copiado", flags and 0x0100 != 0)
        assertTrue("RA", flags and 0x0080 != 0)
        assertEquals("RCODE 3 = NXDOMAIN", 3, flags and 0x000F)
        assertEquals(1, r[5].toInt()) // QDCOUNT
        assertEquals(0, r[7].toInt() or r[9].toInt() or r[11].toInt()) // sem respostas, autoridade ou adicionais
        assertNull("analisar só aceita consultas, não respostas", DnsPacote.analisar(r))
        val comoConsulta = r.copyOf().also { it[2] = (it[2].toInt() and 0x7F).toByte() } // tira o bit QR só para ler a pergunta
        assertEquals("instagram.com", DnsPacote.analisar(comoConsulta)!!.nome)
        assertEquals(12 + 1 + 9 + 1 + 3 + 1 + 4, r.size) // só cabeçalho + pergunta (EDNS descartado)
    }
}

class PacoteIpTeste {
    private val a = byteArrayOf(10, 77, 0, 2)
    private val b = byteArrayOf(10, 77, 0, 1)

    @Test
    fun montaELeDeVolta() {
        val dados = consultaDns("exemplo.com")
        val p = PacoteIp.montarUdp(a, 40000, b, 53, dados)
        val u = PacoteIp.lerUdp(p)!!
        assertArrayEquals(a, u.origem); assertArrayEquals(b, u.destino)
        assertEquals(40000, u.portaOrigem); assertEquals(53, u.portaDestino)
        assertArrayEquals(dados, u.dados)
    }

    @Test
    fun cabecalhoIpEUdpTemSomaDeVerificacaoValida() {
        val dados = consultaDns("exemplo.com")
        val p = PacoteIp.montarUdp(a, 40000, b, 53, dados)
        assertEquals("cabeçalho IP soma 0xFFFF", 0xFFFF, somaInternet(p, 0, 20))
        assertEquals(4, p[0].toInt() shr 4); assertEquals(17, p[9].toInt())
        assertEquals(p.size, ((p[2].toInt() and 0xFF) shl 8) or (p[3].toInt() and 0xFF))
        // UDP: pseudo-cabeçalho + segmento também soma 0xFFFF
        val pseudo = ByteArray(12 + p.size - 20)
        System.arraycopy(p, 12, pseudo, 0, 8); pseudo[9] = 17
        val lenUdp = p.size - 20
        pseudo[10] = (lenUdp shr 8).toByte(); pseudo[11] = lenUdp.toByte()
        System.arraycopy(p, 20, pseudo, 12, lenUdp)
        assertEquals(0xFFFF, somaInternet(pseudo, 0, pseudo.size))
    }

    @Test
    fun ignoraQueNaoEUdpIpv4() {
        val p = PacoteIp.montarUdp(a, 1, b, 53, ByteArray(3))
        assertNull(PacoteIp.lerUdp(p.copyOf(10)))
        val tcp = p.copyOf().also { it[9] = 6 }
        assertNull(PacoteIp.lerUdp(tcp))
        val v6 = p.copyOf().also { it[0] = 0x60 }
        assertNull(PacoteIp.lerUdp(v6))
        assertNull(PacoteIp.lerUdp(ByteArray(0)))
    }
}

class ResolvedorDnsTeste {
    private val dnsVirtual = byteArrayOf(10, 77, 0, 1)
    private val app = byteArrayOf(10, 77, 0, 2)
    private val lista = ListaBloqueio.deJson("""{"grupos":[{"id":"g","ativo":true,"dominios":["instagram.com"]}]}""")
    private val resolvedor = ResolvedorDns(dnsVirtual)

    private fun pacote(nome: String, destino: ByteArray = dnsVirtual, porta: Int = 53) =
        PacoteIp.montarUdp(app, 51000, destino, porta, consultaDns(nome)).let { it to it.size }

    @Test
    fun dominioBloqueadoRecebeNaoExisteNaHoraSemEncaminhar() {
        val (p, n) = pacote("www.instagram.com")
        val d = resolvedor.decidir(p, n, lista)
        assertTrue(d is Decisao.Responder)
        val resposta = PacoteIp.lerUdp((d as Decisao.Responder).pacote)!!
        assertArrayEquals(app, resposta.destino); assertArrayEquals(dnsVirtual, resposta.origem)
        assertEquals(51000, resposta.portaDestino); assertEquals(53, resposta.portaOrigem)
        assertEquals(3, ((resposta.dados[2].toInt() and 0xFF) shl 8 or (resposta.dados[3].toInt() and 0xFF)) and 0xF)
    }

    @Test
    fun dominioLivreEEncaminhadoComOPayloadOriginal() {
        val (p, n) = pacote("example.com")
        val d = resolvedor.decidir(p, n, lista)
        assertTrue(d is Decisao.Encaminhar)
        val c = (d as Decisao.Encaminhar).consulta
        assertArrayEquals(consultaDns("example.com"), c.dados)
        val volta = PacoteIp.lerUdp(resolvedor.embrulharResposta(c, byteArrayOf(1, 2, 3)))!!
        assertArrayEquals(app, volta.destino); assertEquals(51000, volta.portaDestino)
        assertArrayEquals(byteArrayOf(1, 2, 3), volta.dados)
    }

    @Test
    fun domínioSemelhanteNaoEBloqueado() {
        val (p, n) = pacote("notinstagram.com")
        assertTrue(resolvedor.decidir(p, n, lista) is Decisao.Encaminhar)
    }

    @Test
    fun tudoQueNaoEConsultaParaODnsVirtualEIgnorado() {
        val (p1, n1) = pacote("instagram.com", destino = byteArrayOf(8, 8, 8, 8))
        assertEquals(Decisao.Ignorar, resolvedor.decidir(p1, n1, lista))
        val (p2, n2) = pacote("instagram.com", porta = 80)
        assertEquals(Decisao.Ignorar, resolvedor.decidir(p2, n2, lista))
        assertEquals(Decisao.Ignorar, resolvedor.decidir(ByteArray(7), 7, lista))
        val lixoUdp = PacoteIp.montarUdp(app, 5, dnsVirtual, 53, ByteArray(30) { 0x7F })
        assertEquals(Decisao.Ignorar, resolvedor.decidir(lixoUdp, lixoUdp.size, lista))
    }

    @Test
    fun listaNovaValeNaHora() {
        val (p, n) = pacote("tiktok.com")
        assertTrue(resolvedor.decidir(p, n, lista) is Decisao.Encaminhar)
        val maior = lista.comItem(ItemLista.criar(TipoItem.DOMINIO, "tiktok.com")!!)
        assertTrue(resolvedor.decidir(p, n, maior) is Decisao.Responder)
    }

    @Test
    fun cotaAtivaLiberaDominioDaListaMasPornografiaSempreVence() {
        val listaCompleta = ListaPadrao.carregar(dev = false)
        val excecoesAdulteradas = ExcecoesCotaAtivas(
            dominiosLiberados = setOf("instagram.com", "cdninstagram.com", "pornhub.com", "porno-lista-teste.com"),
        )
        val pornoExternos = setOf("porno-lista-teste.com")

        val (ig, igN) = pacote("www.instagram.com")
        assertTrue(resolvedor.decidir(ig, igN, listaCompleta, excecoesAdulteradas, pornoExternos) is Decisao.Encaminhar)

        val (yt, ytN) = pacote("youtube.com")
        assertTrue(resolvedor.decidir(yt, ytN, listaCompleta, excecoesAdulteradas, pornoExternos) is Decisao.Responder)

        // Pornografia vence SEMPRE, mesmo presente em ExcecoesCotaAtivas adulteradas.
        for (adulto in listOf("pornhub.com", "br.pornhub.com", "site.xxx", "porno-lista-teste.com")) {
            val (p, n) = pacote(adulto)
            assertTrue("$adulto deve receber NXDOMAIN sempre", resolvedor.decidir(p, n, listaCompleta, excecoesAdulteradas, pornoExternos) is Decisao.Responder)
        }
    }

    @Test
    fun emenda1SafeSearchNuncaBloqueiaGoogleOuBingNoDns() {
        val listaCompleta = ListaPadrao.carregar(dev = false)
        for (busca in listOf("google.com", "www.google.com", "bing.com", "www.bing.com", "drive.google.com")) {
            val (p, n) = pacote(busca)
            assertTrue("$busca deve ser encaminhado ao DNS upstream", resolvedor.decidir(p, n, listaCompleta) is Decisao.Encaminhar)
        }
    }
}

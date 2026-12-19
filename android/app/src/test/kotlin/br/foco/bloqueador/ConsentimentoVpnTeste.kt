package br.foco.bloqueador

import br.foco.bloqueador.nucleo.EstadoReconexaoVpn
import java.io.IOException
import org.junit.Assert.*
import org.junit.Test

class ConsentimentoVpnTeste {
    @Test fun perdaDeConsentimentoFechaMesmoSemCallback() {
        val vpn = EstadoReconexaoVpn()
        vpn.aoAbrirTunel()
        vpn.aoSolicitarReconexao()
        val passo = vpn.avaliar(true, 100, false)
        assertTrue("túnel ainda ativo sem consentimento", passo.fecharTunel)
        assertTrue(passo.gravarSessao)
        assertFalse(passo.tentarReligar)
        assertFalse(passo.encerrar)
        vpn.aoFecharTunel()
        assertFalse(vpn.avaliar(true, 6000, false).gravarSessao)
        assertFalse(vpn.avaliar(true, 12000, false).tentarReligar)
    }

    @Test fun revogacaoDuranteLeituraDescartaPacoteDaGeracaoAntiga() {
        var aberto = true
        val entregues = mutableListOf<Int>()
        lerConsultas({ aberto }, { aberto = false; 48 }, { entregues.add(it) },
            { fail("fechamento deliberado não é erro") }, { fail("não deve solicitar recuperação") })
        assertTrue("consulta entregue após fechamento: $entregues", entregues.isEmpty())
    }

    @Test fun falhasSeguidasGeramUmAvisoPorLeitorSemAnteciparTentativa() {
        val vpn = EstadoReconexaoVpn()
        var avisos = 0
        var erros = 0
        repeat(4) { ciclo ->
            val ms = ciclo * 5000L
            assertTrue(vpn.avaliar(true, ms, true).tentarReligar)
            vpn.aoAbrirTunel()
            lerConsultas({ vpn.tunelAtivo }, {
                if (ciclo % 2 == 0) -1 else throw IOException("leitura interrompida")
            }, { fail() }, { erros++ }, { avisos++; vpn.aoFecharTunel() })
            assertEquals(ciclo + 1, avisos)
            assertFalse(vpn.avaliar(true, ms + 4999, true).tentarReligar)
        }
        assertEquals(2, erros)
        assertFalse(vpn.avaliar(false, 20000, true).tentarReligar)
    }

    @Test fun revogacaoPendenteSemPermissaoVencePedidoDeReconexao() {
        val vpn = EstadoReconexaoVpn()
        vpn.aoAbrirTunel()
        vpn.aoSolicitarReconexao()
        vpn.aoRevogar()
        val passo = vpn.avaliar(true, 100, false)
        assertTrue(passo.fecharTunel)
        assertFalse(passo.tentarReligar)
        vpn.aoFecharTunel()
        assertFalse(vpn.avaliar(true, 10000, false).tentarReligar)
        vpn.aoSolicitarReconexao()
        assertTrue(vpn.avaliar(true, 10001, true).tentarReligar)
    }

    @Test fun fimTemPrioridadeMesmoComConsentimentoEPedidoPendente() {
        val vpn = EstadoReconexaoVpn()
        vpn.aoAbrirTunel()
        vpn.aoRevogar()
        vpn.aoSolicitarReconexao()
        val fim = vpn.avaliar(false, 5000, true)
        assertTrue(fim.encerrar && fim.fecharTunel)
        assertFalse(fim.tentarReligar)
        vpn.aoFecharTunel()
        assertFalse(vpn.avaliar(false, 15000, true).tentarReligar)
    }
}

package br.foco.bloqueador

import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PainelPermissoesTeste {
    @Test fun desenvolvimentoExigeDnsCompativelAcessibilidadeEVpn() {
        assertTrue(impedimentoInicioPainel(true, true, true, true)!!.contains("DNS particular"))
        assertTrue(impedimentoInicioPainel(true, false, false, true)!!.contains("Acessibilidade"))
        assertTrue(impedimentoInicioPainel(true, false, true, false)!!.contains("VPN"))
        assertNull(impedimentoInicioPainel(true, false, true, true))
    }

    @Test fun producaoExigeDnsCompativelAcessibilidadeEVpn() {
        assertTrue(impedimentoInicioPainel(false, true, true, true)!!.contains("DNS particular"))
        assertTrue(impedimentoInicioPainel(false, false, false, true)!!.contains("Acessibilidade"))
        assertTrue(impedimentoInicioPainel(false, false, true, false)!!.contains("VPN"))
        assertNull(impedimentoInicioPainel(false, false, true, true))
    }
}

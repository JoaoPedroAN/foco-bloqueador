package br.foco.bloqueador

import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PainelPermissoesTeste {
    @Test fun desenvolvimentoExigeDnsCompativelAcessibilidadeVpnEHoraDeRede() {
        assertTrue(impedimentoInicioPainel(true, true, true, true, true)!!.contains("DNS particular"))
        assertTrue(impedimentoInicioPainel(true, false, false, true, true)!!.contains("Acessibilidade"))
        assertTrue(impedimentoInicioPainel(true, false, true, false, true)!!.contains("VPN"))
        assertTrue(impedimentoInicioPainel(true, false, true, true, false)!!.contains("hora de rede"))
        assertNull(impedimentoInicioPainel(true, false, true, true, true))
    }

    @Test fun producaoPermaneceBloqueadaMesmoComTodasAsPrecondicoes() {
        assertTrue(impedimentoInicioPainel(false, false, true, true, true)!!.contains("proteção Android"))
    }
}

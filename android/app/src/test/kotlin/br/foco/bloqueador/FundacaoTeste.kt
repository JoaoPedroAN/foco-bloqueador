package br.foco.bloqueador

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/**
 * Prova a fundação (PLANO A00): os dois ambientes (dev e prod) existem e seguem
 * a tabela da seção 3.3 do plano. O teste roda nos dois sabores; cada um confere o seu.
 */
class FundacaoTeste {

    @Test
    fun limitesDaSessaoSeguemOAmbiente() {
        if (BuildConfig.EH_DEV) {
            assertEquals(1, Fundacao.sessaoMinimaMin)
            assertEquals(5, Fundacao.sessaoMaximaMin)
        } else {
            assertEquals(5, Fundacao.sessaoMinimaMin)
            assertEquals(12 * 60, Fundacao.sessaoMaximaMin)
        }
    }

    @Test
    fun pacoteDevTemSufixoEProdNao() {
        if (BuildConfig.EH_DEV) {
            assertEquals("br.foco.bloqueador.dev", BuildConfig.APPLICATION_ID)
        } else {
            assertEquals("br.foco.bloqueador", BuildConfig.APPLICATION_ID)
        }
    }

    @Test
    fun ambosAmbientesPodemCoexistirNoMesmoAparelho() {
        assertEquals("br.foco.bloqueador", Fundacao.PACOTE_PRODUCAO)
        assertEquals("br.foco.bloqueador.dev", Fundacao.PACOTE_DEV)
        assertTrue(Fundacao.PACOTE_DEV != Fundacao.PACOTE_PRODUCAO)
    }

    @Test
    fun tituloDaTelaInicialEFoco() {
        assertEquals("Foco", Fundacao.TITULO)
    }
}

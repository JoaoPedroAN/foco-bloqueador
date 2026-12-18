package br.foco.bloqueador

import org.junit.Assert.*
import org.junit.Test
import java.io.IOException

class CicloVpnTeste {
    private fun terminar(ler: () -> Int) {
        var avisos = 0
        lerConsultas({ true }, ler, { fail() }, {}, { avisos++ })
        assertEquals("leitor morto sem aviso ao controlador", 1, avisos)
    }

    @Test fun eof() = terminar { -1 }
    @Test fun excecao() = terminar { throw IOException() }
    @Test fun fechamentoNormal() {
        var aberto = true
        lerConsultas({ aberto }, { aberto = false; -1 }, { fail() }, { fail() }, { fail() })
    }

    @Test fun workerNaoConfundeFalhaComSucesso() {
        assertEquals(ResultadoAgenda.OCIOSA, solicitarJanela(false, 0, {}) { fail() })
        assertEquals(ResultadoAgenda.SOLICITADA, solicitarJanela(true, 0, {}) {})
        for (n in 0..3) {
            var erros = 0
            val resultado = solicitarJanela(true, n, { erros++ }) { throw IllegalStateException() }
            assertEquals(1, erros)
            assertEquals(if (n < 2) ResultadoAgenda.REPETIR else ResultadoAgenda.FALHA, resultado)
        }
    }
}

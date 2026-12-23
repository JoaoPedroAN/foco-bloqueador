package br.foco.bloqueador.nucleo

import java.io.File
import java.time.Instant
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder

class RepositorioCotasTeste {
    @get:Rule val pasta = TemporaryFolder()
    private val lista = ListaPadrao.carregar(dev = false)
    private val pornoExternos = setOf("porno-lista-teste.com", "adulto-stevenblack.org")
    private val arquivo get() = File(pasta.root, "cotas.json")

    @Test
    fun salvaECarregaEstadoCompletoAtomicidade() {
        val reg = RegistroCotas(
            versao = 1,
            regras = listOf(
                RegraCota(TipoAlvoCota.GRUPO, "instagram", 10),
                RegraCota(TipoAlvoCota.DOMINIO, "reddit.com", 15),
            ),
            dia = EstadoDiaCotas(
                dataLocal = "2026-12-23",
                proximoResetMinimoUtc = Instant.parse("2026-12-24T03:00:00Z"),
                ultimaHoraUtc = Instant.parse("2026-12-23T18:30:00Z"),
                semRedeNoDia = false,
                consumidoSegundos = mapOf("grupo:instagram" to 240L, "dominio:reddit.com" to 0L),
                ativos = listOf(
                    CotaAtiva(
                        chave = "grupo:instagram",
                        iniciadoEmUtc = Instant.parse("2026-12-23T18:26:00Z"),
                        ultimoCheckpointUtc = Instant.parse("2026-12-23T18:30:00Z"),
                    ),
                ),
            ),
        )
        val repo = RepositorioCotas(arquivo)
        repo.salvar(reg, lista, pornoExternos)
        assertFalse(File(pasta.root, "cotas.json.tmp").exists())
        val carregado = repo.carregar(lista, pornoExternos)
        assertEquals(reg, carregado)
    }

    @Test
    fun quedaNoMeioDaGravacaoPreservaArquivoAnterior() {
        val inicial = RegistroCotas(regras = listOf(RegraCota(TipoAlvoCota.GRUPO, "instagram", 10)))
        RepositorioCotas(arquivo).salvar(inicial, lista, pornoExternos)
        val atualizado = RegistroCotas(regras = listOf(RegraCota(TipoAlvoCota.GRUPO, "youtube", 15)))
        try {
            RepositorioCotas(arquivo, aoMeioDaGravacao = { error("falha simulada") }).salvar(atualizado, lista, pornoExternos)
            fail("deveria lançar")
        } catch (_: IllegalStateException) {
        }
        assertEquals(inicial.regras, RepositorioCotas(arquivo).carregar(lista, pornoExternos).regras)
    }

    @Test
    fun salvarRecusaRegraDePornografiaOuSafeSearch() {
        val repo = RepositorioCotas(arquivo)
        val proibidas = listOf(
            RegraCota(TipoAlvoCota.GRUPO, "pornografia", 10),
            RegraCota(TipoAlvoCota.DOMINIO, "pornhub.com", 10),
            RegraCota(TipoAlvoCota.DOMINIO, "porno-lista-teste.com", 10),
            RegraCota(TipoAlvoCota.DOMINIO, "google.com", 10),
            RegraCota(TipoAlvoCota.PACOTE, "com.pornhub.app", 10),
        )
        for (regra in proibidas) {
            try {
                repo.salvar(RegistroCotas(regras = listOf(regra)), lista, pornoExternos)
                fail("deveria recusar salvar ${regra.chave}")
            } catch (_: IllegalArgumentException) {
            }
        }
        assertFalse(arquivo.exists())
    }

    @Test
    fun carregarDescartaRegrasEAtivosAdulteradosDePornografiaESafeSearch() {
        arquivo.writeText(
            """{
                "versao": 1,
                "regras": [
                    {"tipo":"grupo","alvo":"pornografia","minutosDiarios":60},
                    {"tipo":"dominio","alvo":"pornhub.com","minutosDiarios":30},
                    {"tipo":"dominio","alvo":"sub.adulto-stevenblack.org","minutosDiarios":30},
                    {"tipo":"dominio","alvo":"www.google.com","minutosDiarios":30},
                    {"tipo":"pacote","alvo":"com.pornhub.app","minutosDiarios":30},
                    {"tipo":"categoria","alvo":"pornografia","minutosDiarios":30},
                    {"tipo":"grupo","alvo":"grupo-que-nao-existe","minutosDiarios":15},
                    {"tipo":"grupo","alvo":"instagram","minutosDiarios":10}
                ],
                "dia": {
                    "dataLocal": "2026-12-23",
                    "proximoResetMinimoUtc": "2026-12-24T03:00:00Z",
                    "ultimaHoraUtc": "2026-12-23T15:00:00Z",
                    "semRedeNoDia": false,
                    "consumidoSegundos": {},
                    "ativos": [
                        {"chave":"dominio:pornhub.com","iniciadoEmUtc":"2026-12-23T14:59:00Z","ultimoCheckpointUtc":"2026-12-23T15:00:00Z"}
                    ]
                }
            }""",
        )
        val logs = mutableListOf<String>()
        val carregado = RepositorioCotas(arquivo).carregar(lista, pornoExternos) { logs += it }
        assertEquals(listOf(RegraCota(TipoAlvoCota.GRUPO, "instagram", 10)), carregado.regras)
        assertNotNull(carregado.dia)
        assertTrue("ativo adulterado deve ser descartado", carregado.dia!!.ativos.isEmpty())
        assertTrue(logs.any { it.contains("pornografia") })
    }

    @Test
    fun arquivoCorrompidoVaiParaQuarentenaFailClosed() {
        arquivo.writeText("{ json quebrado")
        val logs = mutableListOf<String>()
        val carregado = RepositorioCotas(arquivo).carregar(lista, pornoExternos) { logs += it }
        assertTrue(carregado.regras.isEmpty())
        assertTrue(File(pasta.root, "cotas.json.corrompida").isFile)
        assertTrue(logs.any { it.contains("corrompido") })
    }
}

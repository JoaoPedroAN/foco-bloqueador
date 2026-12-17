package br.foco.bloqueador.nucleo

import java.io.File
import java.nio.file.Files
import java.time.Duration
import java.time.Instant
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Test

class RepositorioSessaoTeste {
    private fun pasta(): File = Files.createTempDirectory("foco").toFile()
    private val estado = EstadoSessao(
        inicioUtc = Instant.parse("2026-12-20T10:00:00Z"),
        fimUtc = Instant.parse("2026-12-20T10:30:00Z"),
        duracaoSegundos = 1800,
        ultimoHorarioUtc = Instant.parse("2026-12-20T10:05:00Z"),
        iniciadaSemRede = true,
    )

    @Test
    fun semArquivoNaoHaSessao() {
        assertNull(RepositorioSessao(File(pasta(), "sessao.json")).carregar())
    }

    @Test
    fun salvaECarregaIgual() {
        val repo = RepositorioSessao(File(pasta(), "sessao.json"))
        repo.salvar(estado)
        assertEquals(estado, repo.carregar())
    }

    @Test
    fun gravacaoAtomicaNaoDeixaTemporarioEPreservaOAnteriorSeCairNoMeio() {
        val dir = pasta()
        val arquivo = File(dir, "sessao.json")
        RepositorioSessao(arquivo).salvar(estado)
        val novo = estado.copy(ultimoHorarioUtc = Instant.parse("2026-12-20T10:20:00Z"))
        try {
            RepositorioSessao(arquivo, aoMeioDaGravacao = { error("queda de energia") }).salvar(novo)
            fail("deveria ter lançado")
        } catch (_: IllegalStateException) {
        }
        assertEquals("o arquivo anterior fica intacto", estado, RepositorioSessao(arquivo).carregar())
        RepositorioSessao(arquivo).salvar(novo)
        assertEquals(novo, RepositorioSessao(arquivo).carregar())
        assertFalse(File(dir, "sessao.json.tmp").exists())
    }

    @Test
    fun arquivoIlegivelLancaECorrompidaEnaoViraSemSessao() {
        val arquivo = File(pasta(), "sessao.json").apply { writeText("{ isto não é json") }
        try {
            RepositorioSessao(arquivo).carregar()
            fail("deveria lançar SessaoCorrompidaException")
        } catch (_: SessaoCorrompidaException) {
        }
    }

    @Test
    fun jsonSemCamposLancaCorrompida() {
        val arquivo = File(pasta(), "sessao.json").apply { writeText("{}") }
        try {
            RepositorioSessao(arquivo).carregar()
            fail("deveria lançar SessaoCorrompidaException")
        } catch (_: SessaoCorrompidaException) {
        }
    }

    @Test
    fun sessaoRestauradaDoDiscoContinuaDeOndeParou() {
        val relogios = Relogios(MonotonicoFalso(Duration.ofHours(1)), SistemaFalso(estado.inicioUtc), RedeFalsa(estado.inicioUtc))
        val sessao = Sessao.iniciar(Duration.ofMinutes(30), relogios, Limites.Producao).sessao!!
        val repo = RepositorioSessao(File(pasta(), "sessao.json"))
        repo.salvar(sessao.gerarEstado())
        val volta = Sessao.restaurar(repo.carregar()!!, relogios)
        assertEquals(sessao.fimUtc, volta.fimUtc)
        assertTrue(volta.ativa)
    }
}

class RepositorioListaTeste {
    @Test
    fun semArquivoDevolveNulo() {
        val dir = Files.createTempDirectory("foco").toFile()
        assertNull(RepositorioLista(File(dir, "lista.json")).carregar())
    }

    @Test
    fun salvaECarregaAListaIncluindoItemAdicionado() {
        val dir = Files.createTempDirectory("foco").toFile()
        val repo = RepositorioLista(File(dir, "lista.json"))
        val lista = ListaPadrao.carregar(dev = false).comItem(ItemLista.criar(TipoItem.DOMINIO, "exemplo.com")!!)
        repo.salvar(lista)
        val volta = repo.carregar()
        assertNotNull(volta)
        assertTrue(volta!!.bloqueia("www.exemplo.com"))
        assertEquals(lista.itensAtivos(), volta.itensAtivos())
        assertFalse(File(dir, "lista.json.tmp").exists())
    }
}

class ListaPadraoTeste {
    @Test
    fun listaDeProducaoEhValidaEBloqueiaOQueOPlanoManda() {
        val l = ListaPadrao.carregar(dev = false)
        assertEquals(emptyList<String>(), l.validar())
        assertTrue(l.bloqueia("www.instagram.com"))
        assertTrue(l.bloqueia("m.youtube.com"))
        assertTrue(l.bloqueia("t.me"))
        assertTrue(l.bloqueiaPacote("org.telegram.messenger"))
        assertTrue(l.bloqueiaPacote("com.instagram.android"))
        assertTrue(l.itensAtivos().any { it.tipo == TipoItem.CATEGORIA && it.valor == "pornografia" })
    }

    @Test
    fun driveENuncaBloqueado() {
        val l = ListaPadrao.carregar(dev = false)
        assertFalse(l.bloqueia("drive.google.com"))
        assertFalse(l.bloqueia("google.com"))
    }

    @Test
    fun listaDevUsaDominiosDeTesteFocoLocal() {
        // O APK de produção não leva padrao-dev.json (build.gradle.kts), então só o sabor dev confere a lista de teste.
        org.junit.Assume.assumeTrue(br.foco.bloqueador.BuildConfig.EH_DEV)
        val l = ListaPadrao.carregar(dev = true)
        assertEquals(emptyList<String>(), l.validar())
        assertTrue(l.bloqueia("bloqueio-teste.foco.local"))
        assertFalse(l.bloqueia("instagram.com"))
    }

    @Test
    fun listaDoBuildAtualSegueOAmbiente() {
        assertEquals(ListaPadrao.carregar(br.foco.bloqueador.BuildConfig.EH_DEV).itensAtivos(), ListaPadrao.atual.itensAtivos())
    }
}

class DemonstracaoTeste {
    @Test
    fun roteiroMostraAdicaoAceitaERemocaoTravada() {
        val inicio = Instant.parse("2026-12-20T10:00:00Z")
        val relogios = Relogios(MonotonicoFalso(Duration.ofHours(1)), SistemaFalso(inicio), RedeFalsa(inicio))
        val linhas = Demonstracao.executar(relogios, ListaPadrao.carregar(dev = false), Limites.Producao, java.time.ZoneOffset.ofHours(-3))
        assertEquals("Sessão iniciada: restam 5:00", linhas[0])
        assertTrue(linhas.any { it.startsWith("Adicionar exemplo.com na sessão: aceito") })
        assertTrue(linhas.any { it.contains("recusado — Remoção travada até 07:05") })
    }
}

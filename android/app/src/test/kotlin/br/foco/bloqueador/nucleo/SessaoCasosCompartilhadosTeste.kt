package br.foco.bloqueador.nucleo

import java.time.Duration
import java.time.Instant
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.junit.runners.Parameterized

/** Executa os roteiros de especificacao/casos-sessao.json (os MESMOS do Windows) contra o motor Kotlin. */
@RunWith(Parameterized::class)
class SessaoCasosCompartilhadosTeste(private val nome: String) {

    companion object {
        @JvmStatic
        @Parameterized.Parameters(name = "{0}")
        fun nomes(): List<String> = Especificacao.objetos(Especificacao.sessao().getJSONArray("casos")).map { it.getString("nome") }
    }

    private fun minutos(passo: JSONObject, campo: String): Duration =
        Duration.ofMillis(Math.round(passo.getDouble(campo) * 60_000))

    @Test
    fun executaORoteiro() {
        val raiz = Especificacao.sessao()
        val caso = Especificacao.objetos(raiz.getJSONArray("casos")).single { it.getString("nome") == nome }
        val limites = if (caso.getString("perfil") == "dev") Limites.Dev else Limites.Producao

        var tempoReal = Instant.parse(raiz.getString("inicioRealUtc"))
        var deslocamento = Duration.ZERO
        var redeDisponivel = true
        var mono = MonotonicoFalso(Duration.ofHours(100))
        val sistema = SistemaFalso()
        val rede = RedeFalsa()
        fun sincronizar() {
            sistema.agoraUtc = tempoReal + deslocamento
            rede.hora = if (redeDisponivel) tempoReal else null
        }
        fun relogios() = Relogios(mono, sistema, rede)
        sincronizar()

        var sessao: Sessao? = null
        for (passo in Especificacao.objetos(caso.getJSONArray("passos"))) {
            when (val op = passo.getString("op")) {
                "iniciar" -> {
                    val r = Sessao.iniciar(minutos(passo, "minutos"), relogios(), limites)
                    assertEquals(passo.getBoolean("aceita"), r.aceita)
                    if (r.aceita) sessao = r.sessao else assertEquals(passo.getString("motivo"), r.motivo!!.paraTexto())
                }
                "avancar" -> {
                    val dt = minutos(passo, "minutos")
                    tempoReal += dt; mono.avancar(dt); sincronizar()
                }
                "relogioSistema" -> { deslocamento = minutos(passo, "deslocamentoMinutos"); sincronizar() }
                "rede" -> { redeDisponivel = passo.getBoolean("disponivel"); sincronizar() }
                "reiniciar" -> {
                    // Salva (passando pelo JSON, como no disco), desliga, liga com contador zerado, restaura.
                    val json = sessao!!.gerarEstado().paraJson()
                    tempoReal += minutos(passo, "desligadoMinutos")
                    redeDisponivel = passo.getBoolean("rede")
                    mono = MonotonicoFalso(Duration.ofSeconds(3))
                    sincronizar()
                    sessao = Sessao.restaurar(EstadoSessao.deJson(json), relogios())
                }
                "ressincronizar" -> sessao!!.ressincronizar(relogios())
                "verificar" -> {
                    if (passo.optBoolean("semSessao", false)) { assertNull(sessao); continue }
                    assertNotNull(sessao)
                    if (passo.has("restanteMinutos"))
                        assertEquals(passo.getDouble("restanteMinutos"), sessao!!.tempoRestante.toMillis() / 60_000.0, 1e-4)
                    if (passo.has("ativa")) assertEquals(passo.getBoolean("ativa"), sessao!!.ativa)
                    if (passo.has("provisoria")) assertEquals(passo.getBoolean("provisoria"), sessao!!.provisoria)
                    if (passo.has("fimUtc")) assertEquals(Instant.parse(passo.getString("fimUtc")), sessao!!.fimUtc)
                }
                else -> error("Passo desconhecido no JSON: $op")
            }
        }
    }
}

class SessaoSemPararTeste {
    @Test
    fun naoExisteOperacaoDePararNemCancelar() {
        val proibidos = Regex("parar|cancelar|encerrar|interromper|stop|cancel", RegexOption.IGNORE_CASE)
        val metodos = Sessao::class.java.methods.map { it.name }
        assertTrue("Sessao não pode ter operação de parar: " + metodos.filter { proibidos.containsMatchIn(it) }, metodos.none { proibidos.containsMatchIn(it) })
    }

    @Test
    fun casosCompartilhadosTemOsVinteESeisRoteiros() {
        assertEquals(26, Especificacao.sessao().getJSONArray("casos").length())
        assertFalse(Especificacao.sessao().getJSONArray("casos").length() == 0)
    }
}

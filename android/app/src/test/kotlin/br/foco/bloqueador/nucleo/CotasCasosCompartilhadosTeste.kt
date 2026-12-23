package br.foco.bloqueador.nucleo

import java.io.File
import java.time.Duration
import java.time.Instant
import java.time.ZoneOffset
import org.json.JSONArray
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import org.junit.runner.RunWith
import org.junit.runners.Parameterized

/** Executa todos os casos compartilhados de `especificacao/casos-cotas.json` (paridade Windows + Android). */
@RunWith(Parameterized::class)
class CotasCasosCompartilhadosTeste(private val nome: String, private val caso: JSONObject) {
    @get:Rule val pasta = TemporaryFolder()

    companion object {
        @JvmStatic
        @Parameterized.Parameters(name = "{0}")
        fun casos(): List<Array<Any>> {
            val raiz = Especificacao.cotas()
            val lista = raiz.getJSONArray("casos")
            require(lista.length() >= 32) { "Esperados >= 32 casos em casos-cotas.json, encontrados ${lista.length()}" }
            return (0 until lista.length()).map { i ->
                val obj = lista.getJSONObject(i)
                arrayOf(obj.getString("nome"), obj)
            }
        }
    }

    private fun JSONArray.strings(): List<String> = (0 until length()).map { getString(it) }

    @Test
    fun executaRoteiroCompartilhado() {
        val raiz = Especificacao.cotas()
        val dominiosPorno = raiz.getJSONArray("dominiosPornoExternos").strings().toSet()
        val base = ListaPadrao.carregar(dev = false)
        val extras = caso.optJSONArray("gruposExtras")
        val lista = if (extras != null) {
            val gruposExtras = ListaBloqueio.deJson(
                JSONObject().put("versao", 1).put("grupos", extras).toString(),
            ).grupos
            ListaBloqueio(base.versao, base.grupos + gruposExtras)
        } else {
            base
        }

        var realUtc = Instant.parse(caso.optString("inicioRealUtc").ifBlank { raiz.getString("inicioRealUtc") })
        val fusoMin = if (caso.has("fusoMinutos")) caso.getInt("fusoMinutos") else raiz.getInt("fusoMinutosPadrao")
        var fuso = ZoneOffset.ofTotalSeconds(fusoMin * 60)
        var deslocamentoSistemaSeg = 0L
        var redeDisponivel = true
        var mono = MonotonicoFalso(Duration.ofHours(1))
        val sistema = SistemaFalso(realUtc)
        val rede = RedeFalsa(realUtc)

        var bloqueioAtivo = false
        var corrompida = false
        var telaInterativa = true

        val arquivoCotas = File(pasta.root, "cotas.json")
        val repo = RepositorioCotas(arquivoCotas)
        var motor = MotorCotas(Relogios(mono, sistema, rede), { fuso }, { dominiosPorno })

        val passos = caso.getJSONArray("passos")
        for (i in 0 until passos.length()) {
            val p = passos.getJSONObject(i)
            when (val op = p.getString("op")) {
                "bloqueio" -> {
                    val novoAtivo = p.getBoolean("ativo")
                    val novaCorrompida = p.optBoolean("corrompida", false)
                    if (bloqueioAtivo && !novoAtivo) {
                        motor.pausarTodas(bloqueioAtivo = false, corrompida = false)
                    }
                    bloqueioAtivo = novoAtivo
                    corrompida = novaCorrompida
                    if (corrompida) {
                        motor.avancar(bloqueioAtivo, corrompida = true, telaInterativa = telaInterativa)
                    }
                }
                "salvarRegras" -> {
                    val arr = p.getJSONArray("regras")
                    val novas = (0 until arr.length()).map { idx ->
                        val r = arr.getJSONObject(idx)
                        val tipo = TipoAlvoCota.deTexto(r.getString("tipo"))
                            ?: error("$nome passo $i: tipo inválido ${r.getString("tipo")}")
                        RegraCota(tipo, r.getString("alvo"), r.getInt("minutosDiarios"))
                    }
                    val res = motor.salvarRegras(novas, lista, bloqueioAtivo, corrompida)
                    assertEquals("$nome passo $i salvarRegras.aceita", p.getBoolean("aceita"), res.aceita)
                    if (p.has("codigoErro")) {
                        assertEquals("$nome passo $i salvarRegras.codigoErro", p.getString("codigoErro"), res.codigo)
                    }
                }
                "ativar" -> {
                    val tipo = TipoAlvoCota.deTexto(p.getString("tipo"))!!
                    val alvo = p.getString("alvo")
                    val res = motor.ativar(tipo, alvo, lista, bloqueioAtivo, corrompida)
                    assertEquals("$nome passo $i ativar.aceita", p.getBoolean("aceita"), res.aceita)
                    if (p.has("codigoErro")) {
                        assertEquals("$nome passo $i ativar.codigoErro", p.getString("codigoErro"), res.codigo)
                    }
                }
                "pausar" -> {
                    val tipo = TipoAlvoCota.deTexto(p.getString("tipo"))!!
                    val alvo = p.getString("alvo")
                    val res = motor.pausar(tipo, alvo, bloqueioAtivo, corrompida)
                    if (p.has("aceita")) {
                        assertEquals("$nome passo $i pausar.aceita", p.getBoolean("aceita"), res.aceita)
                    }
                }
                "avancar" -> {
                    val segs = p.getLong("segundos")
                    realUtc = realUtc.plusSeconds(segs)
                    mono.avancar(Duration.ofSeconds(segs))
                    sistema.agoraUtc = realUtc.plusSeconds(deslocamentoSistemaSeg)
                    rede.hora = if (redeDisponivel) realUtc else null
                    motor.avancar(bloqueioAtivo, corrompida, telaInterativa)
                }
                "tela" -> {
                    telaInterativa = p.getBoolean("interativa")
                    motor.avancar(bloqueioAtivo, corrompida, telaInterativa)
                }
                "relogioSistema" -> {
                    deslocamentoSistemaSeg = p.getLong("deslocamentoSegundos")
                    sistema.agoraUtc = realUtc.plusSeconds(deslocamentoSistemaSeg)
                }
                "fuso" -> {
                    fuso = ZoneOffset.ofTotalSeconds(p.getInt("minutos") * 60)
                }
                "rede" -> {
                    redeDisponivel = p.getBoolean("disponivel")
                    rede.hora = if (redeDisponivel) realUtc else null
                }
                "reiniciar" -> {
                    repo.salvar(motor.gerarRegistro(), lista, dominiosPorno)
                    val desligado = p.getLong("desligadoSegundos")
                    val redePos = p.getBoolean("rede")
                    val mesmoBoot = p.optBoolean("mesmoBoot", false)
                    realUtc = realUtc.plusSeconds(desligado)
                    redeDisponivel = redePos
                    sistema.agoraUtc = realUtc.plusSeconds(deslocamentoSistemaSeg)
                    rede.hora = if (redeDisponivel) realUtc else null
                    if (mesmoBoot) {
                        mono.avancar(Duration.ofSeconds(desligado))
                    } else {
                        mono = MonotonicoFalso(Duration.ofSeconds(2))
                    }
                    motor = MotorCotas(Relogios(mono, sistema, rede), { fuso }, { dominiosPorno })
                    val registro = repo.carregar(lista, dominiosPorno)
                    motor.restaurarAposReinicio(registro, lista)
                }
                "carregarJsonAdulterado" -> {
                    arquivoCotas.writeText(p.getString("json"), Charsets.UTF_8)
                    val registro = repo.carregar(lista, dominiosPorno)
                    motor = MotorCotas(Relogios(mono, sistema, rede), { fuso }, { dominiosPorno })
                    motor.restaurarAposReinicio(registro, lista)
                }
                "verificar" -> {
                    val resumos = motor.resumo(lista, bloqueioAtivo, corrompida)
                    val excecoes = motor.calcularExcecoes(lista, bloqueioAtivo, corrompida)
                    if (p.has("regrasCount")) {
                        assertEquals("$nome passo $i regrasCount", p.getInt("regrasCount"), resumos.size)
                    }
                    if (p.has("chave")) {
                        val chave = p.getString("chave")
                        val item = resumos.single { it.chave == chave }
                        if (p.has("emUso")) {
                            assertEquals("$nome passo $i $chave emUso", p.getBoolean("emUso"), item.emUso)
                        }
                        if (p.has("consumidoSegundos")) {
                            assertEquals("$nome passo $i $chave consumido", p.getLong("consumidoSegundos"), item.consumidoSegundos)
                        }
                        if (p.has("restanteSegundos")) {
                            assertEquals("$nome passo $i $chave restante", p.getLong("restanteSegundos"), item.restanteSegundos)
                        }
                    }
                    p.optJSONArray("permiteDominios")?.strings()?.forEach { d ->
                        assertFalse("$nome passo $i $d não deveria ser pornografia", ClassificadorPornografia.ehDominioPornografia(d, dominiosPorno))
                        assertTrue("$nome passo $i $d deveria ser permitido pela cota", excecoes.permiteDominio(d, dominiosPorno))
                    }
                    p.optJSONArray("bloqueiaDominios")?.strings()?.forEach { d ->
                        val bloqueado = ClassificadorPornografia.ehDominioPornografia(d, dominiosPorno) ||
                            (lista.bloqueia(d) && !excecoes.permiteDominio(d, dominiosPorno))
                        assertTrue("$nome passo $i $d deveria continuar bloqueado", bloqueado)
                    }
                    p.optJSONArray("permiteProcessos")?.strings()?.forEach { pr ->
                        assertTrue("$nome passo $i processo $pr deveria ser permitido", excecoes.permiteProcesso(pr))
                    }
                    p.optJSONArray("bloqueiaProcessos")?.strings()?.forEach { pr ->
                        val bloqueado = ClassificadorPornografia.ehAppPornografia(pr) ||
                            (lista.bloqueiaProcesso(pr) && !excecoes.permiteProcesso(pr))
                        assertTrue("$nome passo $i processo $pr deveria continuar bloqueado", bloqueado)
                    }
                    p.optJSONArray("permitePacotes")?.strings()?.forEach { pkg ->
                        assertTrue("$nome passo $i pacote $pkg deveria ser permitido", excecoes.permitePacote(pkg))
                    }
                    p.optJSONArray("bloqueiaPacotes")?.strings()?.forEach { pkg ->
                        val bloqueado = ClassificadorPornografia.ehPacotePornografia(pkg) ||
                            (lista.bloqueiaPacote(pkg) && !excecoes.permitePacote(pkg))
                        assertTrue("$nome passo $i pacote $pkg deveria continuar bloqueado", bloqueado)
                    }
                    p.optJSONArray("naoEhPornografiaDominios")?.strings()?.forEach { d ->
                        assertFalse("$nome passo $i falso positivo de pornografia em $d", ClassificadorPornografia.ehDominioPornografia(d, dominiosPorno))
                    }
                    p.optJSONArray("ehPornografiaDominios")?.strings()?.forEach { d ->
                        assertTrue("$nome passo $i deveria detectar pornografia em $d", ClassificadorPornografia.ehDominioPornografia(d, dominiosPorno))
                    }
                    p.optJSONArray("ehSafeSearchProtegido")?.strings()?.forEach { d ->
                        assertTrue("$nome passo $i deveria detectar SafeSearch em $d", ClassificadorPornografia.ehDominioProtegidoSafeSearch(d))
                    }
                }
                else -> error("$nome passo $i: operação desconhecida '$op'")
            }
        }
    }
}

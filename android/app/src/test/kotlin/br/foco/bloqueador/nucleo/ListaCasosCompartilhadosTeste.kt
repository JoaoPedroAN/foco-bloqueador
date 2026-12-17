package br.foco.bloqueador.nucleo

import java.time.Duration
import java.time.Instant
import java.time.ZoneOffset
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Test
import org.junit.runner.RunWith
import org.junit.runners.Parameterized

private fun textoOuNulo(o: JSONObject, campo: String): String? = if (o.isNull(campo)) null else o.getString(campo)

@RunWith(Parameterized::class)
class NormalizacaoDeDominiosCompartilhadaTeste(private val entrada: String, private val esperado: String?) {
    companion object {
        @JvmStatic
        @Parameterized.Parameters(name = "[{0}] -> {1}")
        fun casos(): List<Array<Any?>> = Especificacao.objetos(Especificacao.lista().getJSONArray("normalizacao"))
            .map { arrayOf(it.getString("entrada"), textoOuNulo(it, "dominio")) }
    }

    @Test
    fun normaliza() = assertEquals(esperado, Dominios.normalizar(entrada))
}

@RunWith(Parameterized::class)
class ProcessosCompartilhadosTeste(private val entrada: String, private val esperado: String?) {
    companion object {
        @JvmStatic
        @Parameterized.Parameters(name = "[{0}] -> {1}")
        fun casos(): List<Array<Any?>> = Especificacao.objetos(Especificacao.lista().getJSONArray("processos"))
            .map { arrayOf(it.getString("entrada"), textoOuNulo(it, "processo")) }
    }

    @Test
    fun normaliza() = assertEquals(esperado, ItemLista.criar(TipoItem.PROCESSO_WINDOWS, entrada)?.valor)
}

@RunWith(Parameterized::class)
class PacotesCompartilhadosTeste(private val entrada: String, private val esperado: String?) {
    companion object {
        @JvmStatic
        @Parameterized.Parameters(name = "[{0}] -> {1}")
        fun casos(): List<Array<Any?>> = Especificacao.objetos(Especificacao.lista().getJSONArray("pacotes"))
            .map { arrayOf(it.getString("entrada"), textoOuNulo(it, "pacote")) }
    }

    @Test
    fun normaliza() = assertEquals(esperado, ItemLista.criar(TipoItem.PACOTE_ANDROID, entrada)?.valor)
}

/** Roteiros de edição da lista (com e sem sessão ativa), os mesmos do Windows. */
@RunWith(Parameterized::class)
class EdicaoDeListaCompartilhadaTeste(private val nome: String) {
    companion object {
        @JvmStatic
        @Parameterized.Parameters(name = "{0}")
        fun nomes(): List<String> = Especificacao.objetos(Especificacao.lista().getJSONArray("edicao")).map { it.getString("nome") }
    }

    private fun item(e: JSONObject): ItemLista? {
        val tipo = when (val t = e.getString("tipo")) {
            "dominio" -> TipoItem.DOMINIO
            "processo" -> TipoItem.PROCESSO_WINDOWS
            "pacote" -> TipoItem.PACOTE_ANDROID
            "categoria" -> TipoItem.CATEGORIA
            "listaExterna" -> TipoItem.LISTA_EXTERNA
            "redirecionamento" -> TipoItem.REDIRECIONAMENTO
            else -> error("tipo desconhecido: $t")
        }
        // "semNormalizar": monta o item na marra, como um chamador mal-comportado faria.
        if (e.optBoolean("semNormalizar", false)) return ItemLista(tipo, e.getString("valor"))
        return ItemLista.criar(tipo, e.getString("valor"))
    }

    private fun conferir(esperado: JSONObject, campo: String, reais: List<String>) {
        if (!esperado.has(campo)) return
        val lista = esperado.getJSONArray(campo)
        val esperados = (0 until lista.length()).map { lista.getString(it) }.sorted()
        assertEquals(campo, esperados, reais.sorted())
    }

    @Test
    fun executaORoteiro() {
        val raiz = Especificacao.lista()
        val caso = Especificacao.objetos(raiz.getJSONArray("edicao")).single { it.getString("nome") == nome }
        val fuso = ZoneOffset.ofTotalSeconds(raiz.getInt("fusoMinutos") * 60)
        val servico = ServicoLista(fuso)

        var sessao: Sessao? = null
        if (!caso.isNull("sessao")) {
            val s = caso.getJSONObject("sessao")
            val inicio = Instant.parse(raiz.getString("inicioSessaoUtc"))
            val mono = MonotonicoFalso(Duration.ofHours(1))
            val relogios = Relogios(mono, SistemaFalso(inicio), RedeFalsa(inicio))
            sessao = Sessao.iniciar(Duration.ofMillis(Math.round(s.getDouble("minutos") * 60_000)), relogios, Limites.Producao).sessao!!
            if (s.has("avancarMinutos")) mono.avancar(Duration.ofMillis(Math.round(s.getDouble("avancarMinutos") * 60_000)))
        }

        val atual = ListaBloqueio.deJson(caso.getJSONObject("lista").toString())
        val op = caso.getJSONObject("operacao")
        val esperado = caso.getJSONObject("esperado")
        val resultado: ResultadoLista = if (op.getString("tipo") == "adicionar") {
            val item = item(op.getJSONObject("item"))
            if (item == null) {
                assertFalse(esperado.getBoolean("aceita"))
                ResultadoLista(false, atual, "Item inválido.", emptyList())
            } else servico.adicionar(atual, item, sessao)
        } else {
            servico.salvar(atual, ListaBloqueio.deJson(op.getJSONObject("lista").toString()), sessao)
        }

        assertEquals(esperado.getBoolean("aceita"), resultado.aceita)
        if (esperado.has("mensagem")) assertEquals(esperado.getString("mensagem"), resultado.mensagem)
        val ativos = resultado.lista.itensAtivos()
        fun valores(t: TipoItem) = ativos.filter { it.tipo == t }.map { it.valor }
        conferir(esperado, "dominiosAtivos", valores(TipoItem.DOMINIO))
        conferir(esperado, "processosAtivos", valores(TipoItem.PROCESSO_WINDOWS))
        conferir(esperado, "categoriasAtivas", valores(TipoItem.CATEGORIA))
        conferir(esperado, "listasExternasAtivas", valores(TipoItem.LISTA_EXTERNA))
        conferir(esperado, "redirecionamentosAtivos", valores(TipoItem.REDIRECIONAMENTO))
        conferir(esperado, "pacotesAtivos", valores(TipoItem.PACOTE_ANDROID))
    }
}

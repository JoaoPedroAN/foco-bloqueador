package br.foco.bloqueador.nucleo

import org.json.JSONArray
import org.json.JSONObject

/** Redirecionamento de domínio (busca segura: www.google.com ⇒ forcesafesearch.google.com). */
data class Redirecionamento(val de: String, val para: String)

/** Um grupo da lista (Instagram, YouTube...) que o usuário liga ou desliga de uma vez. */
data class GrupoBloqueio(
    val id: String = "",
    val nome: String = "",
    val ativo: Boolean = true,
    val dominios: List<String> = emptyList(),
    val processosWindows: List<String> = emptyList(),
    val pacotesAndroid: List<String> = emptyList(),
    /** Categorias mantidas por terceiros (ex.: "pornografia", via DNS Cloudflare for Families). */
    val categorias: List<String> = emptyList(),
    /** Listas externas baixadas fora da sessão (ex.: "stevenblack-porn"). */
    val listasExternas: List<String> = emptyList(),
    val redirecionamentos: List<Redirecionamento> = emptyList(),
)

/**
 * A lista de bloqueios: grupos com domínios, processos do Windows e pacotes do Android.
 * Imutável: toda alteração devolve uma lista nova. Domínio bloqueia também os subdomínios.
 */
class ListaBloqueio(val versao: Int = 1, val grupos: List<GrupoBloqueio> = emptyList()) {

    companion object {
        const val ID_PERSONALIZADOS = "personalizados"

        private fun textos(o: JSONObject, campo: String): List<String> {
            val a = o.optJSONArray(campo) ?: return emptyList()
            return (0 until a.length()).map { a.getString(it) }
        }

        fun deJson(json: String): ListaBloqueio {
            val raiz = JSONObject(json)
            val grupos = raiz.optJSONArray("grupos") ?: JSONArray()
            return ListaBloqueio(
                versao = raiz.optInt("versao", 1),
                grupos = (0 until grupos.length()).map { i ->
                    val g = grupos.getJSONObject(i)
                    val redirs = g.optJSONArray("redirecionamentos") ?: JSONArray()
                    GrupoBloqueio(
                        id = g.optString("id", ""),
                        nome = g.optString("nome", ""),
                        ativo = g.optBoolean("ativo", true),
                        dominios = textos(g, "dominios"),
                        processosWindows = textos(g, "processosWindows"),
                        pacotesAndroid = textos(g, "pacotesAndroid"),
                        categorias = textos(g, "categorias"),
                        listasExternas = textos(g, "listasExternas"),
                        redirecionamentos = (0 until redirs.length()).map {
                            val r = redirs.getJSONObject(it)
                            Redirecionamento(r.getString("de"), r.getString("para"))
                        },
                    )
                },
            )
        }
    }

    fun paraJson(): String = JSONObject()
        .put("versao", versao)
        .put("grupos", JSONArray(grupos.map { g ->
            JSONObject()
                .put("id", g.id).put("nome", g.nome).put("ativo", g.ativo)
                .put("dominios", JSONArray(g.dominios))
                .put("processosWindows", JSONArray(g.processosWindows))
                .put("pacotesAndroid", JSONArray(g.pacotesAndroid))
                .put("categorias", JSONArray(g.categorias))
                .put("listasExternas", JSONArray(g.listasExternas))
                .put("redirecionamentos", JSONArray(g.redirecionamentos.map { JSONObject().put("de", it.de).put("para", it.para) }))
        }))
        .toString(2)

    private val ativos: Set<ItemLista> by lazy {
        val itens = LinkedHashSet<ItemLista>()
        for (g in grupos.filter { it.ativo }) {
            g.dominios.forEach { itens += ItemLista(TipoItem.DOMINIO, it) }
            g.processosWindows.forEach { itens += ItemLista(TipoItem.PROCESSO_WINDOWS, it) }
            g.pacotesAndroid.forEach { itens += ItemLista(TipoItem.PACOTE_ANDROID, it) }
            // Proteções que não são domínio/processo/pacote (categoria de DNS, lista externa, busca segura)
            // também contam como "ativas" para a trava de remoção (revisão W02 r1).
            g.categorias.forEach { itens += ItemLista(TipoItem.CATEGORIA, it) }
            g.listasExternas.forEach { itens += ItemLista(TipoItem.LISTA_EXTERNA, it) }
            g.redirecionamentos.forEach { itens += ItemLista(TipoItem.REDIRECIONAMENTO, ItemLista.valorRedirecionamento(it.de, it.para)) }
        }
        itens
    }

    /** Tudo o que está bloqueando agora (só grupos ligados). */
    fun itensAtivos(): Set<ItemLista> = ativos

    /** O host (ou um domínio acima dele) está bloqueado? "www.instagram.com" casa com "instagram.com"; "notinstagram.com" não. */
    fun bloqueia(host: String?): Boolean {
        var h = Dominios.normalizar(host) ?: return false
        while (true) {
            if (ItemLista(TipoItem.DOMINIO, h) in ativos) return true
            val ponto = h.indexOf('.')
            if (ponto < 0) return false
            h = h.substring(ponto + 1)
        }
    }

    fun bloqueiaProcesso(nome: String?): Boolean = ItemLista.criar(TipoItem.PROCESSO_WINDOWS, nome)?.let { it in ativos } ?: false

    fun bloqueiaPacote(pacote: String?): Boolean = ItemLista.criar(TipoItem.PACOTE_ANDROID, pacote)?.let { it in ativos } ?: false

    /** Problemas encontrados (lista vazia = válida): ids repetidos, itens não normalizados ou inválidos. */
    fun validar(): List<String> {
        val erros = mutableListOf<String>()
        grupos.groupBy { it.id }.filter { it.value.size > 1 }.forEach { erros += "Grupo repetido: '${it.key}'." }
        for (g in grupos) {
            if (g.id.isBlank()) erros += "Grupo sem id."
            g.dominios.filter { Dominios.normalizar(it) != it }.forEach { erros += "Domínio inválido: '$it'." }
            g.processosWindows.filter { ItemLista.criar(TipoItem.PROCESSO_WINDOWS, it)?.valor != it }.forEach { erros += "Processo inválido: '$it'." }
            g.pacotesAndroid.filter { ItemLista.criar(TipoItem.PACOTE_ANDROID, it)?.valor != it }.forEach { erros += "Pacote inválido: '$it'." }
            g.categorias.filter { ItemLista.criar(TipoItem.CATEGORIA, it)?.valor != it }.forEach { erros += "Categoria inválida: '$it'." }
            g.listasExternas.filter { ItemLista.criar(TipoItem.LISTA_EXTERNA, it)?.valor != it }.forEach { erros += "Lista externa inválida: '$it'." }
            for (r in g.redirecionamentos) {
                val v = ItemLista.valorRedirecionamento(r.de, r.para)
                if (ItemLista.criar(TipoItem.REDIRECIONAMENTO, v)?.valor != v) erros += "Redirecionamento inválido: '${r.de}' ⇒ '${r.para}'."
            }
        }
        return erros
    }

    /** Devolve uma lista com o item a mais, no grupo "personalizados" (criado se não existir e ligado). */
    fun comItem(item: ItemLista): ListaBloqueio {
        if (item in ativos) return this
        val novos = grupos.toMutableList()
        val idx = novos.indexOfFirst { it.id == ID_PERSONALIZADOS }
        val g0 = if (idx >= 0) novos[idx] else GrupoBloqueio(id = ID_PERSONALIZADOS, nome = "Adicionados por mim", ativo = true)
        val g1 = when (item.tipo) {
            TipoItem.DOMINIO -> g0.copy(dominios = g0.dominios.filter { it != item.valor } + item.valor)
            TipoItem.PROCESSO_WINDOWS -> g0.copy(processosWindows = g0.processosWindows.filter { it != item.valor } + item.valor)
            TipoItem.PACOTE_ANDROID -> g0.copy(pacotesAndroid = g0.pacotesAndroid.filter { it != item.valor } + item.valor)
            TipoItem.CATEGORIA -> g0.copy(categorias = g0.categorias.filter { it != item.valor } + item.valor)
            TipoItem.LISTA_EXTERNA -> g0.copy(listasExternas = g0.listasExternas.filter { it != item.valor } + item.valor)
            TipoItem.REDIRECIONAMENTO -> {
                val p = item.valor.split("=>")
                g0.copy(redirecionamentos = g0.redirecionamentos.filter { ItemLista.valorRedirecionamento(it.de, it.para) != item.valor } + Redirecionamento(p[0], p[1]))
            }
        }.copy(ativo = true) // adicionar liga: o item precisa valer na hora
        if (idx >= 0) novos[idx] = g1 else novos += g1
        return ListaBloqueio(versao, novos)
    }

    /** Lista sem esse domínio em nenhum grupo (a interface usa ao remover; o serviço decide se pode). */
    fun semDominio(dominio: String) = ListaBloqueio(versao, grupos.map { g -> g.copy(dominios = g.dominios.filter { it != dominio }) })

    /** Lista com o grupo ligado ou desligado. */
    fun comGrupoAtivo(id: String, ativo: Boolean) = ListaBloqueio(versao, grupos.map { g -> if (g.id == id) g.copy(ativo = ativo) else g })
}

object ListaPadrao {
    /** Carrega a lista padrão embutida (fonte única: listas/padrao.json; dev: listas/padrao-dev.json, PLANO 3.3). */
    fun carregar(dev: Boolean): ListaBloqueio {
        val nome = if (dev) "padrao-dev.json" else "padrao.json"
        val fluxo = ListaPadrao::class.java.classLoader!!.getResourceAsStream(nome)
            ?: error("Recurso embutido não encontrado: $nome")
        return fluxo.use { ListaBloqueio.deJson(it.readBytes().toString(Charsets.UTF_8)) }
    }

    /** A lista padrão do build atual (dev ou produção). */
    val atual: ListaBloqueio get() = carregar(br.foco.bloqueador.BuildConfig.EH_DEV)
}

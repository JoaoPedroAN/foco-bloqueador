package br.foco.bloqueador.nucleo

import java.io.File
import java.time.Instant
import org.json.JSONArray
import org.json.JSONObject

internal class RepositorioAgenda(private val arquivo: File) {
    private fun lista(regras: List<Horario>) = JSONArray().apply {
        for (h in regras) put(JSONObject().put("dias", JSONArray(h.dias.toList()))
            .put("inicio", h.inicio).put("fim", h.fim).put("ligado", h.ligado))
    }

    fun salvar(a: Agenda) {
        val json = JSONObject().put("regras", lista(a.regras))
        a.proposta?.let { json.put("proposta", lista(it)).put("aplica", a.aplica!!.toString()) }
        gravarAtomicamente(arquivo, json.toString(), null)
    }

    private fun ler(itens: JSONArray) = List(itens.length()) {
        val obj = itens.getJSONObject(it)
        val dias = obj.getJSONArray("dias")
        Horario(List(dias.length(), dias::getInt).toSet(), obj.getInt("inicio"),
            obj.getInt("fim"), obj.getBoolean("ligado")).also { require(it.valido) }
    }

    fun carregar(): Agenda {
        if (!arquivo.exists()) return Agenda()
        val obj = JSONObject(arquivo.readText())
        val regras = ler(obj.getJSONArray("regras"))
        val proposta = obj.optJSONArray("proposta") ?: return Agenda(regras)
        return Agenda(regras, ler(proposta), Instant.parse(obj.getString("aplica")))
    }
}

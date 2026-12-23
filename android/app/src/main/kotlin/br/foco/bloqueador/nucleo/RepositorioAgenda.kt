package br.foco.bloqueador.nucleo

import java.io.File
import java.nio.file.Files
import java.nio.file.StandardCopyOption
import java.time.Instant
import org.json.JSONArray
import org.json.JSONObject

/** Agenda legível em JSON, porém sem a janela livre mínima de segurança (legado 24h). */
class AgendaInseguraException(mensagem: String) : Exception(mensagem)

/** Apenas a proposta pendente em agenda.json viola a janela mínima de segurança; [regrasValidas] permanecem íntegras. */
class PropostaInseguraException(val regrasValidas: List<Horario>, mensagem: String) : Exception(mensagem)

internal class RepositorioAgenda(private val arquivo: File) {
    private fun lista(regras: List<Horario>) = JSONArray().apply {
        for (h in regras) put(JSONObject().put("dias", JSONArray(h.dias.toList()))
            .put("inicio", h.inicio).put("fim", h.fim).put("ligado", h.ligado))
    }

    fun salvar(a: Agenda) {
        require(Agenda.valida(a.regras)) { Agenda.ERRO_JANELA_SEGURA }
        if (a.proposta != null) {
            require(a.aplica != null) { "Proposta sem instante de aplicação." }
            require(Agenda.valida(a.proposta)) { Agenda.ERRO_JANELA_SEGURA }
            require(Agenda.temJanelaLivreSegura(a.regras + a.proposta)) { Agenda.ERRO_UNIAO_H3 }
        }
        val json = JSONObject().put("regras", lista(a.regras))
        a.proposta?.let { json.put("proposta", lista(it)).put("aplica", a.aplica!!.toString()) }
        gravarAtomicamente(arquivo, json.toString(), null)
    }

    private fun ler(itens: JSONArray): List<Horario> {
        require(itens.length() <= Agenda.MAXIMO_REGRAS) { Agenda.ERRO_LIMITE_REGRAS }
        return List(itens.length()) {
            val obj = itens.getJSONObject(it)
            val dias = obj.getJSONArray("dias")
            Horario(List(dias.length(), dias::getInt).toSet(), obj.getInt("inicio"),
                obj.getInt("fim"), obj.getBoolean("ligado")).also { require(it.valido) }
        }
    }

    fun quarentenar(): File {
        val destino = File(arquivo.path + ".corrompida")
        if (arquivo.isFile) {
            Files.copy(arquivo.toPath(), destino.toPath(), StandardCopyOption.REPLACE_EXISTING)
        }
        return destino
    }

    fun carregar(): Agenda {
        if (!arquivo.exists()) return Agenda()
        val obj = JSONObject(arquivo.readText(Charsets.UTF_8))
        val regrasJson = obj.getJSONArray("regras")
        if (regrasJson.length() > Agenda.MAXIMO_REGRAS) {
            throw AgendaInseguraException(Agenda.ERRO_LIMITE_REGRAS)
        }
        val regras = ler(regrasJson)
        if (!Agenda.temJanelaLivreSegura(regras)) {
            throw AgendaInseguraException(Agenda.ERRO_JANELA_SEGURA)
        }
        val propostaJson = obj.optJSONArray("proposta") ?: return Agenda(regras)
        val proposta = try {
            ler(propostaJson)
        } catch (e: Exception) {
            throw PropostaInseguraException(regras, "Proposta pendente inválida: ${e.message}")
        }
        val aplica = try {
            Instant.parse(obj.getString("aplica"))
        } catch (e: Exception) {
            throw PropostaInseguraException(regras, "Instante de aplicação inválido: ${e.message}")
        }
        if (!Agenda.temJanelaLivreSegura(proposta) || !Agenda.temJanelaLivreSegura(regras + proposta)) {
            throw PropostaInseguraException(regras, Agenda.ERRO_UNIAO_H3)
        }
        return Agenda(regras, proposta, aplica)
    }
}

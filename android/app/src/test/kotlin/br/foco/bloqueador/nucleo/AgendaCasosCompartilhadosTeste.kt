package br.foco.bloqueador.nucleo

import java.io.File
import java.time.*
import org.json.JSONArray
import org.json.JSONObject
import org.junit.Assert.*
import org.junit.Test
import org.junit.runner.RunWith
import org.junit.runners.Parameterized

@RunWith(Parameterized::class)
class AgendaCasosCompartilhadosTeste(private val caso: JSONObject) {
    companion object {
        @JvmStatic @Parameterized.Parameters(name = "{index}")
        fun casos(): List<JSONObject> {
            val json = File(System.getProperty("foco.especificacao"), "casos-agenda.json").readText()
            val casos = JSONObject(json).getJSONArray("casos")
            require(casos.length() >= 45)
            return List(casos.length(), casos::getJSONObject)
        }
    }

    private fun JSONArray.horarios() = List(length()) {
        val h = getJSONObject(it)
        val dias = h.getJSONArray("Dias")
        fun minuto(campo: String) = LocalTime.parse(h.getString(campo)).toSecondOfDay() / 60
        Horario(List(dias.length(), dias::getInt).toSet(), minuto("Inicio"), minuto("Fim"), h.getBoolean("Ligado"))
    }

    @Test fun conferir() {
        val id = caso.getString("id")
        fun hora(chave: String) = caso.optString(chave).takeIf { it.isNotEmpty() }?.let { OffsetDateTime.parse(it).toInstant() }
        val agora = hora("rede") ?: hora("agora")!!
        val zona = ZoneOffset.ofHours(caso.optInt("fuso"))
        var agenda = Agenda(caso.getJSONArray("base").horarios())
        caso.optJSONArray("proposta")?.let {
            val salva = agenda.salvar(it.horarios(), agora, zona)
            assertEquals(id, caso.optBoolean("recusada"), salva == null)
            if (salva != null) agenda = salva
        }
        if (caso.optBoolean("cancelar")) agenda = agenda.cancelar()
        val instante = hora("verificar") ?: agora
        agenda = agenda.vigente(instante)
        assertEquals(id, caso.optBoolean("espera"), agenda.aplica != null)
        val (ativa, mudanca) = agenda.consultar(instante, zona, agora.plusSeconds(60L * caso.optInt("manual")))
        assertEquals(id, caso.getBoolean("ativa"), ativa)
        hora("mudanca")?.let { assertEquals(id, it, mudanca) }
    }
}

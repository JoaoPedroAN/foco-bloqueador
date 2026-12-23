package br.foco.bloqueador.nucleo

import java.io.File
import org.json.JSONArray
import org.json.JSONObject

/** Lê os arquivos de especificacao/ compartilhados com o Windows (mesmo arquivo, nada copiado). */
object Especificacao {
    private fun ler(nome: String): JSONObject {
        val pasta = System.getProperty("foco.especificacao")
            ?: error("Propriedade foco.especificacao não definida (veja android/app/build.gradle.kts)")
        return JSONObject(File(pasta, nome).readText(Charsets.UTF_8))
    }

    fun sessao(): JSONObject = ler("casos-sessao.json")
    fun lista(): JSONObject = ler("casos-lista.json")
    fun agenda(): JSONObject = ler("casos-agenda.json")
    fun cotas(): JSONObject = ler("casos-cotas.json")

    fun objetos(arr: JSONArray): List<JSONObject> = (0 until arr.length()).map { arr.getJSONObject(it) }
}

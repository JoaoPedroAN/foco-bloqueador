package br.foco.bloqueador.nucleo

import java.time.Instant
import org.json.JSONException
import org.json.JSONObject

/** O que é gravado em sessao.json para a sessão sobreviver a reinícios (mesmos campos do Windows). */
data class EstadoSessao(
    val inicioUtc: Instant,
    val fimUtc: Instant,
    val duracaoSegundos: Long,
    /** Último instante "visto" pela sessão, estimado só pelo contador monotônico (nunca pelo relógio do sistema). */
    val ultimoHorarioUtc: Instant,
    /** Sessão nascida sem hora da rede: o fim veio do relógio do sistema e é refeito quando a rede aparecer. */
    val iniciadaSemRede: Boolean = false,
) {
    fun paraJson(): String = JSONObject()
        .put("inicioUtc", inicioUtc.toString())
        .put("fimUtc", fimUtc.toString())
        .put("duracaoSegundos", duracaoSegundos)
        .put("ultimoHorarioUtc", ultimoHorarioUtc.toString())
        .put("iniciadaSemRede", iniciadaSemRede)
        .toString(2)

    companion object {
        /** Lê o JSON; qualquer defeito vira [SessaoCorrompidaException]. */
        fun deJson(json: String): EstadoSessao = try {
            val o = JSONObject(json)
            EstadoSessao(
                inicioUtc = Instant.parse(o.getString("inicioUtc")),
                fimUtc = Instant.parse(o.getString("fimUtc")),
                duracaoSegundos = o.getLong("duracaoSegundos"),
                ultimoHorarioUtc = Instant.parse(o.getString("ultimoHorarioUtc")),
                iniciadaSemRede = o.optBoolean("iniciadaSemRede", false),
            )
        } catch (e: JSONException) {
            throw SessaoCorrompidaException("sessao.json ilegível: ${e.message}", e)
        } catch (e: java.time.format.DateTimeParseException) {
            throw SessaoCorrompidaException("sessao.json com data inválida: ${e.message}", e)
        }
    }
}

/** sessao.json existe mas não pôde ser lido. Nunca tratar como "sem sessão": isso soltaria o bloqueio. */
class SessaoCorrompidaException(mensagem: String, causa: Throwable? = null) : Exception(mensagem, causa)

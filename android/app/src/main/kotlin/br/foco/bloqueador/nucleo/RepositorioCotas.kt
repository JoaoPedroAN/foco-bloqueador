package br.foco.bloqueador.nucleo

import java.io.File
import java.nio.file.Files
import java.nio.file.StandardCopyOption
import java.time.Instant
import java.time.LocalDate
import org.json.JSONArray
import org.json.JSONObject

/**
 * Persistência atômica de `cotas.json` (v1) com Camada 3 de defesa em profundidade:
 * - Recusa gravar qualquer regra relacionada a pornografia ou SafeSearch.
 * - Ao carregar, descarta qualquer regra/ativo proibido ou inválido (mesmo se o arquivo for adulterado).
 * - Arquivo corrompido vai para `cotas.json.corrompida` e retorna vazio (fail-closed: zero exceções).
 */
class RepositorioCotas(
    private val arquivo: File,
    private val aoMeioDaGravacao: (() -> Unit)? = null,
) {
    fun salvar(
        registro: RegistroCotas,
        lista: ListaBloqueio,
        dominiosPornoExternos: Set<String> = emptySet(),
    ) {
        for (r in registro.regras) {
            require(r.minutosDiarios in LimitesCota.MINIMO_MINUTOS..LimitesCota.MAXIMO_MINUTOS) {
                "Duração inválida para cota ${r.chave}."
            }
            require(!ClassificadorPornografia.ehAlvoProibidoParaCota(r.tipo, r.alvo, lista, dominiosPornoExternos)) {
                ClassificadorPornografia.ERRO_PORNOGRAFIA_PROIBIDA
            }
        }
        gravarAtomicamente(arquivo, serializar(registro), aoMeioDaGravacao)
    }

    fun carregar(
        lista: ListaBloqueio,
        dominiosPornoExternos: Set<String> = emptySet(),
        log: (String) -> Unit = {},
    ): RegistroCotas {
        if (!arquivo.exists()) return RegistroCotas()
        return try {
            val texto = arquivo.readText(Charsets.UTF_8)
            val raiz = JSONObject(texto)
            desserializarESanear(raiz, lista, dominiosPornoExternos, log)
        } catch (e: Exception) {
            quarentenar(log, "cotas.json corrompido (${e.message}); restaurando sem cotas (fail-closed).")
            RegistroCotas()
        }
    }

    private fun quarentenar(log: (String) -> Unit, mensagem: String) {
        log(mensagem)
        runCatching {
            val backup = File(arquivo.path + ".corrompida")
            if (arquivo.isFile) {
                Files.copy(arquivo.toPath(), backup.toPath(), StandardCopyOption.REPLACE_EXISTING)
            }
            gravarAtomicamente(arquivo, serializar(RegistroCotas()), null)
        }
    }

    private fun serializar(registro: RegistroCotas): String {
        val regrasJson = JSONArray()
        for (r in registro.regras) {
            regrasJson.put(
                JSONObject()
                    .put("tipo", r.tipo.texto)
                    .put("alvo", r.alvo)
                    .put("minutosDiarios", r.minutosDiarios),
            )
        }
        val raiz = JSONObject()
            .put("versao", registro.versao)
            .put("regras", regrasJson)

        val dia = registro.dia
        if (dia != null) {
            val consumidoJson = JSONObject()
            for ((k, v) in dia.consumidoSegundos) consumidoJson.put(k, v)
            val ativosJson = JSONArray()
            for (a in dia.ativos) {
                ativosJson.put(
                    JSONObject()
                        .put("chave", a.chave)
                        .put("iniciadoEmUtc", a.iniciadoEmUtc.toString())
                        .put("ultimoCheckpointUtc", a.ultimoCheckpointUtc.toString()),
                )
            }
            raiz.put(
                "dia",
                JSONObject()
                    .put("dataLocal", dia.dataLocal)
                    .put("proximoResetMinimoUtc", dia.proximoResetMinimoUtc.toString())
                    .put("ultimaHoraUtc", dia.ultimaHoraUtc.toString())
                    .put("semRedeNoDia", dia.semRedeNoDia)
                    .put("consumidoSegundos", consumidoJson)
                    .put("ativos", ativosJson),
            )
        } else {
            raiz.put("dia", JSONObject.NULL)
        }
        raiz.put("marca", JSONObject.NULL)
        return raiz.toString(2)
    }

    private fun desserializarESanear(
        raiz: JSONObject,
        lista: ListaBloqueio,
        dominiosPornoExternos: Set<String>,
        log: (String) -> Unit,
    ): RegistroCotas {
        val versao = raiz.optInt("versao", 1)
        val regrasJson = raiz.optJSONArray("regras") ?: JSONArray()
        val regras = mutableListOf<RegraCota>()
        val expansoes = mutableListOf<ExpansaoCota>()
        val chaves = HashSet<String>()

        for (i in 0 until regrasJson.length()) {
            if (regras.size >= LimitesCota.MAXIMO_REGRAS) break
            val item = regrasJson.optJSONObject(i) ?: continue
            val tipo = TipoAlvoCota.deTexto(item.optString("tipo", ""))
            if (tipo == null) {
                log("Regra de cota ignorada: tipo inválido.")
                continue
            }
            val minutos = item.optInt("minutosDiarios", -1)
            if (minutos !in LimitesCota.MINIMO_MINUTOS..LimitesCota.MAXIMO_MINUTOS) {
                log("Regra de cota ignorada: duração fora do limite ($minutos).")
                continue
            }
            val regra = RegraCota.criar(tipo, item.optString("alvo", ""), minutos)
            if (regra == null) {
                log("Regra de cota ignorada: alvo inválido.")
                continue
            }
            if (ClassificadorPornografia.ehAlvoProibidoParaCota(regra.tipo, regra.alvo, lista, dominiosPornoExternos)) {
                log("Segurança: regra de cota descartada por violar bloqueio absoluto de pornografia (${regra.chave}).")
                continue
            }
            if (regra.tipo == TipoAlvoCota.GRUPO && lista.grupos.none { it.id == regra.alvo }) {
                log("Regra de cota ignorada: grupo inexistente (${regra.alvo}).")
                continue
            }
            if (regra.tipo == TipoAlvoCota.PACOTE &&
                (regra.alvo in DecisorDeApps.ESSENCIAIS || DecisorDeConfiguracoes.reconhecePacote(regra.alvo))
            ) {
                log("Regra de cota ignorada: pacote essencial (${regra.alvo}).")
                continue
            }
            if (regra.chave in chaves) continue
            val exp = ServicosRelacionados.expandir(regra, lista)
            if (expansoes.any { ServicosRelacionados.seSobrepoem(it, exp) }) {
                log("Regra de cota ignorada por sobreposição (${regra.chave}).")
                continue
            }
            chaves += regra.chave
            regras += regra
            expansoes += exp
        }

        val diaJson = if (raiz.has("dia") && !raiz.isNull("dia")) raiz.getJSONObject("dia") else null
        val dia = diaJson?.let { d ->
            val dataLocal = LocalDate.parse(d.getString("dataLocal")).toString()
            val proximoReset = Instant.parse(d.getString("proximoResetMinimoUtc"))
            val ultimaHora = Instant.parse(d.getString("ultimaHoraUtc"))
            val semRede = d.optBoolean("semRedeNoDia", false)

            val consumido = LinkedHashMap<String, Long>()
            val consJson = d.optJSONObject("consumidoSegundos")
            if (consJson != null) {
                val it = consJson.keys()
                while (it.hasNext()) {
                    val chave = it.next()
                    val v = consJson.optLong(chave, 0L).coerceAtLeast(0L)
                    consumido[chave] = v
                }
            }

            val ativos = mutableListOf<CotaAtiva>()
            val ativosJson = d.optJSONArray("ativos")
            if (ativosJson != null) {
                for (i in 0 until ativosJson.length()) {
                    val a = ativosJson.optJSONObject(i) ?: continue
                    val chave = a.optString("chave", "")
                    if (chave !in chaves) {
                        log("Segurança: cota ativa descartada por não corresponder a regra permitida ($chave).")
                        continue
                    }
                    val iniciado = Instant.parse(a.getString("iniciadoEmUtc"))
                    val checkpoint = Instant.parse(a.getString("ultimoCheckpointUtc"))
                    ativos += CotaAtiva(chave, iniciado, checkpoint)
                }
            }

            EstadoDiaCotas(
                dataLocal = dataLocal,
                proximoResetMinimoUtc = proximoReset,
                ultimaHoraUtc = ultimaHora,
                semRedeNoDia = semRede,
                consumidoSegundos = consumido,
                ativos = ativos,
            )
        }

        return RegistroCotas(versao = versao, regras = regras, dia = dia)
    }
}

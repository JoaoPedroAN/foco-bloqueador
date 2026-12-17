package br.foco.bloqueador.nucleo

import java.io.File
import java.io.FileOutputStream

/** Grava texto com gravação atômica: escreve um temporário, força o disco e renomeia por cima. */
internal fun gravarAtomicamente(arquivo: File, texto: String, aoMeioDaGravacao: (() -> Unit)?) {
    arquivo.absoluteFile.parentFile?.mkdirs()
    val temporario = File(arquivo.path + ".tmp")
    FileOutputStream(temporario).use { fluxo ->
        fluxo.write(texto.toByteArray(Charsets.UTF_8))
        fluxo.flush()
        fluxo.fd.sync()
    }
    aoMeioDaGravacao?.invoke()
    java.nio.file.Files.move(
        temporario.toPath(), arquivo.toPath(),
        java.nio.file.StandardCopyOption.REPLACE_EXISTING, java.nio.file.StandardCopyOption.ATOMIC_MOVE,
    )
}

/** Grava e lê o estado da sessão (sessao.json) de forma atômica, na pasta privada do app. */
class RepositorioSessao(private val arquivo: File, private val aoMeioDaGravacao: (() -> Unit)? = null) {
    fun salvar(estado: EstadoSessao) = gravarAtomicamente(arquivo, estado.paraJson(), aoMeioDaGravacao)

    /** Devolve o estado salvo, ou null se nunca houve sessão. Arquivo ilegível lança [SessaoCorrompidaException]. */
    fun carregar(): EstadoSessao? {
        if (!arquivo.exists()) return null
        val texto = try {
            arquivo.readText(Charsets.UTF_8)
        } catch (e: java.io.IOException) {
            throw SessaoCorrompidaException("não consegui ler sessao.json: ${e.message}", e)
        }
        return EstadoSessao.deJson(texto)
    }
}

/** Grava e lê a lista do usuário (lista.json), com a mesma gravação atômica. */
class RepositorioLista(private val arquivo: File) {
    fun salvar(lista: ListaBloqueio) = gravarAtomicamente(arquivo, lista.paraJson(), null)

    /** Devolve a lista salva, ou null se ainda não há (use [ListaPadrao]). */
    fun carregar(): ListaBloqueio? = if (arquivo.exists()) ListaBloqueio.deJson(arquivo.readText(Charsets.UTF_8)) else null
}

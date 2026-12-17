package br.foco.bloqueador

import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import br.foco.bloqueador.nucleo.ItemLista
import br.foco.bloqueador.nucleo.ListaPadrao
import br.foco.bloqueador.nucleo.RepositorioLista
import br.foco.bloqueador.nucleo.TipoItem
import java.io.File
import java.time.Duration
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith

/** Prova do A03 no emulador: app da lista leva à tela de bloqueio em até ~3 s; app fora da lista abre; depois do fim abre. */
@RunWith(AndroidJUnit4::class)
class AcessibilidadeBloqueiaAppTeste {
    private val alvo = "br.foco.alvo"
    private val livre = "com.android.chrome"

    private fun atividadeNoTopo(): String =
        Regex("""topResumedActivity=ActivityRecord\{\S+ \S+ (\S+)""").find(Shell.executar("dumpsys activity activities"))?.groupValues?.get(1) ?: ""

    /** Espera até [segundos] s a atividade do topo conter [trecho]; devolve os milissegundos gastos ou -1. */
    private fun esperarTopo(trecho: String, segundos: Int): Long {
        val ini = System.currentTimeMillis()
        while (System.currentTimeMillis() - ini < segundos * 1000L) {
            if (atividadeNoTopo().contains(trecho)) return System.currentTimeMillis() - ini
            Thread.sleep(150)
        }
        return -1
    }

    private fun abrir(componente: String) { Shell.executar("am start -n $componente") }
    private fun inicio() { Shell.executar("input keyevent KEYCODE_HOME"); Thread.sleep(800) }

    @Test
    fun acessibilidade_AbrirAppAlvo_MostraTelaDeBloqueio() {
        val ctx = InstrumentationRegistry.getInstrumentation().targetContext
        val servico = "${ctx.packageName}/br.foco.bloqueador.FocoAcessibilidade"
        Shell.executar("settings put secure enabled_accessibility_services $servico")
        Shell.executar("settings put secure accessibility_enabled 1")
        assertTrue("o serviço de Acessibilidade deveria estar ligado", Shell.executar("settings get secure enabled_accessibility_services").contains("FocoAcessibilidade"))

        File(ctx.filesDir, "sessao.json").delete()
        RepositorioLista(File(ctx.filesDir, "lista.json"))
            .salvar(ListaPadrao.atual.comItem(ItemLista.criar(TipoItem.PACOTE_ANDROID, alvo)!!))

        // Antes da sessão o app-alvo abre normalmente.
        abrir("$alvo/.AlvoActivity")
        assertTrue("sem sessão o app-alvo abre", esperarTopo("br.foco.alvo", 8) >= 0)
        inicio()

        val controle = ControleGlobal.obter(ctx)
        assertTrue(controle.iniciar(Duration.ofMinutes(1)).aceita)

        // Com a sessão: app da lista vai para a tela de bloqueio em até ~3 s.
        // O tempo é medido de dentro do app (momento do pedido até a tela de bloqueio aparecer), sem o custo do dumpsys.
        val pedido = System.currentTimeMillis()
        abrir("$alvo/.AlvoActivity")
        val limite = pedido + 8000
        while (BloqueioActivity.ultimaExibicaoMs < pedido && System.currentTimeMillis() < limite) Thread.sleep(50)
        val gasto = BloqueioActivity.ultimaExibicaoMs - pedido
        assertTrue("o app-alvo deveria levar à tela de bloqueio", BloqueioActivity.ultimaExibicaoMs >= pedido)
        assertTrue("a tela de bloqueio levou $gasto ms (limite 3000)", gasto <= 3000)
        assertTrue("a tela de bloqueio deveria estar no topo (topo: ${atividadeNoTopo()})", esperarTopo("BloqueioActivity", 5) >= 0)
        inicio()

        // App fora da lista abre normalmente durante a sessão.
        Shell.executar("am start -a android.intent.action.VIEW -d https://example.com -p $livre")
        assertTrue("app fora da lista abre (topo: ${atividadeNoTopo()})", esperarTopo("chrome", 10) >= 0)
        inicio()

        // Depois do fim da sessão (1 min) o app-alvo abre de novo.
        val fim = System.currentTimeMillis() + 75_000
        while (System.currentTimeMillis() < fim && controle.bloqueioAtivo) Thread.sleep(1000)
        abrir("$alvo/.AlvoActivity")
        assertTrue("depois do fim o app-alvo abre (topo: ${atividadeNoTopo()})", esperarTopo("br.foco.alvo", 8) >= 0)
        assertEquals(false, controle.bloqueioAtivo)
    }
}

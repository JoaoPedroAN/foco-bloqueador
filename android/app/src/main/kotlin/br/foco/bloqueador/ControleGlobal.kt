package br.foco.bloqueador

import android.content.Context
import android.util.Log
import br.foco.bloqueador.nucleo.ControleSessao
import br.foco.bloqueador.nucleo.Limites
import br.foco.bloqueador.nucleo.ListaPadrao
import br.foco.bloqueador.nucleo.RelogioMonotonicoAndroid
import br.foco.bloqueador.nucleo.RelogioRedeHttp
import br.foco.bloqueador.nucleo.RelogioSistemaReal
import br.foco.bloqueador.nucleo.Relogios

/**
 * Um único [ControleSessao] por processo, compartilhado pela VPN e pela Acessibilidade: os dois olham a MESMA sessão,
 * e só um objeto grava o sessao.json. Lê o arquivo na primeira vez (restaura a sessão depois de o processo morrer).
 */
object ControleGlobal {
    private var controle: ControleSessao? = null
    private var relogioRede: RelogioRedeHttp? = null
    @Volatile private var reavaliarAcessibilidade: (() -> Unit)? = null

    fun registrarReavaliacaoAcessibilidade(acao: (() -> Unit)?) {
        reavaliarAcessibilidade = acao
    }

    fun notificarCotaExpirada() {
        reavaliarAcessibilidade?.invoke()
    }

    fun atualizarHora(contexto: Context) {
        obter(contexto)
        relogioRede?.atualizar()
    }

    @Synchronized
    fun obter(contexto: Context): ControleSessao {
        controle?.let { return it }
        val rede = RelogioRedeHttp.padrao(RelogioMonotonicoAndroid())
        val c = ControleSessao(
            contexto.applicationContext.filesDir, Relogios(RelogioMonotonicoAndroid(), RelogioSistemaReal(), rede),
            Limites.atual, { ListaPadrao.atual }, { Log.i("FocoSessao", it) },
            agendaHabilitada = true,
            atualizarRede = { Thread({ rede.atualizar() }, "foco-hora").start() },
            aoExpirarCota = ::notificarCotaExpirada,
        )
        c.carregar()
        relogioRede = rede
        controle = c
        val app = contexto.applicationContext
        Thread({
            rede.atualizar()
            if (c.agenda().regras.isNotEmpty()) AgendaAndroid.verificar(app)
        }, "foco-hora-inicial").start() // não atrasa quem pediu
        return c
    }
}

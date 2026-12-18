package br.foco.bloqueador.nucleo

import java.util.concurrent.atomic.AtomicBoolean

data class PassoVpn(
    val fecharTunel: Boolean,
    val gravarSessao: Boolean,
    val tentarReligar: Boolean,
    val encerrar: Boolean,
)

/** Controla o ciclo de revogação e reconexão da VPN preservando a sessão ativa. */
class EstadoReconexaoVpn(private val intervaloTentativaMs: Long = 5_000L) {
    @Volatile
    var tunelAtivo: Boolean = false
        private set
    private var proximaTentativaMs: Long = 0L
    private val revogacaoPendente = AtomicBoolean()
    private val reconexaoSolicitada = AtomicBoolean()

    fun aoRevogar() {
        revogacaoPendente.set(true)
    }

    fun aoSolicitarReconexao() {
        reconexaoSolicitada.set(true)
    }

    fun aoAbrirTunel() {
        tunelAtivo = true
    }

    fun aoFecharTunel() {
        tunelAtivo = false
    }

    fun avaliar(sessaoAtiva: Boolean, agoraMs: Long, temConsentimento: Boolean): PassoVpn {
        if (!sessaoAtiva) {
            revogacaoPendente.set(false)
            reconexaoSolicitada.set(false)
            return PassoVpn(fecharTunel = tunelAtivo, gravarSessao = true, tentarReligar = false, encerrar = true)
        }
        val foiRevogada = revogacaoPendente.getAndSet(false)
        if (foiRevogada) {
            tunelAtivo = false
            proximaTentativaMs = 0L
        }
        val tentarAgora = reconexaoSolicitada.getAndSet(false)
        var tentarReligar = false
        if (!tunelAtivo && (foiRevogada || tentarAgora || agoraMs >= proximaTentativaMs)) {
            proximaTentativaMs = agoraMs + intervaloTentativaMs
            tentarReligar = temConsentimento
        }
        return PassoVpn(
            fecharTunel = foiRevogada,
            gravarSessao = foiRevogada,
            tentarReligar = tentarReligar,
            encerrar = false,
        )
    }

    fun textoNotificacao(horaFim: String?): String {
        val hora = horaFim.orEmpty()
        return if (tunelAtivo) "Sessão até $hora" else "Sessão até $hora · toque para reconectar a VPN"
    }
}

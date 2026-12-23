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
    private var bloqueadoPorDnsEstrito = false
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

    fun avaliar(sessaoAtiva: Boolean, agoraMs: Long, temConsentimento: Boolean, dnsEstrito: Boolean = false): PassoVpn {
        if (!sessaoAtiva) {
            revogacaoPendente.set(false)
            reconexaoSolicitada.set(false)
            return PassoVpn(fecharTunel = tunelAtivo, gravarSessao = true, tentarReligar = false, encerrar = true)
        }
        // prepare() pode detectar a perda de autorização antes de onRevoke().
        val foiRevogada = revogacaoPendente.getAndSet(false) || (tunelAtivo && !temConsentimento)
        if (foiRevogada) {
            tunelAtivo = false
            proximaTentativaMs = 0L
        }
        val tentarAgora = reconexaoSolicitada.getAndSet(false)
        if (dnsEstrito) {
            val pausaIniciada = !bloqueadoPorDnsEstrito
            bloqueadoPorDnsEstrito = true
            return PassoVpn(
                fecharTunel = tunelAtivo || foiRevogada,
                gravarSessao = pausaIniciada || foiRevogada,
                tentarReligar = false,
                encerrar = false,
            )
        }
        if (bloqueadoPorDnsEstrito) proximaTentativaMs = 0L
        bloqueadoPorDnsEstrito = false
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

    fun textoNotificacao(horaFim: String?, resumoCotaAtiva: String? = null): String {
        val hora = horaFim.orEmpty()
        val base = when {
            bloqueadoPorDnsEstrito -> "Sessão até $hora · VPN pausada por DNS particular estrito"
            tunelAtivo -> "Sessão até $hora"
            else -> "Sessão até $hora · toque para reconectar a VPN"
        }
        return if (resumoCotaAtiva.isNullOrBlank()) base else "$base · Cota em uso: $resumoCotaAtiva"
    }
}

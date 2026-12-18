package br.foco.bloqueador

import android.content.Intent
import android.net.ConnectivityManager
import android.net.VpnService
import android.os.Bundle
import android.provider.Settings
import br.foco.bloqueador.nucleo.DnsParticular
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp

class OrientacaoVpnActivity : ComponentActivity() {
    private var adminAtivo by mutableStateOf(false)
    private var bateriaIsenta by mutableStateOf(false)
    private var sessaoAtiva by mutableStateOf(false)
    private var dnsEstrito by mutableStateOf<String?>(null)
    private val consentimento = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) {
        if (it.resultCode == RESULT_OK && ControleGlobal.obter(this).bloqueioAtivo) FocoVpnService.iniciar(this, 0)
    }

    override fun onResume() {
        super.onResume()
        adminAtivo = FocoAdminReceiver.ativo(this)
        bateriaIsenta = IsencaoDeBateria.concedida(this)
        sessaoAtiva = ControleGlobal.obter(this).bloqueioAtivo
        dnsEstrito = consultarDnsParticularEstrito()
    }

    private fun consultarDnsParticularEstrito(): String? = runCatching {
        if (!FocoVpnService.usaDnsParticularEstrito(this)) return null
        val cm = getSystemService(ConnectivityManager::class.java)
        val servidor = cm?.getLinkProperties(cm.activeNetwork)?.privateDnsServerName
        servidor ?: Settings.Global.getString(contentResolver, "private_dns_specifier") ?: "servidor configurado"
    }.getOrNull()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent {
            MaterialTheme {
                Surface {
                    Column(
                        modifier = Modifier.fillMaxSize().safeDrawingPadding().verticalScroll(rememberScrollState())
                            .padding(horizontal = 20.dp, vertical = 16.dp),
                        verticalArrangement = Arrangement.spacedBy(8.dp),
                    ) {
                        Text("VPN sempre ativa", style = MaterialTheme.typography.headlineMedium)
                        Text(
                            "Antes da sessão, abra as configurações de VPN, toque na engrenagem ao lado de " +
                                "${getString(R.string.app_name)} e ative apenas VPN sempre ativa.",
                        )
                        Text(
                            "Mantenha \"Bloquear conexões sem VPN\" DESLIGADO: a VPN filtra só o DNS (10.77.0.1) e " +
                                "desliga ao fim da sessão (R4); ligar essa opção corta a internet fora do túnel.",
                        )
                        DnsParticular.avisoEstrito(dnsEstrito)?.let { aviso ->
                            val texto = if (sessaoAtiva) {
                                "VPN pausada por DNS particular estrito. O Foco mantém o bloqueio de apps. " +
                                    "A VPN será retomada quando o DNS voltar a um modo compatível."
                            } else aviso
                            Text(texto, color = MaterialTheme.colorScheme.error)
                            if (!sessaoAtiva) {
                                TextButton(onClick = { startActivity(Intent(Settings.ACTION_WIRELESS_SETTINGS)) }) {
                                    Text("Abrir configurações de DNS particular")
                                }
                            }
                        }
                        Button(onClick = { startActivity(Intent(Settings.ACTION_VPN_SETTINGS)) }) {
                            Text("Abrir configurações de VPN")
                        }
                        if (sessaoAtiva && dnsEstrito == null) {
                            TextButton(onClick = ::restaurarVpn) { Text("Reconectar VPN durante a sessão") }
                        }
                        if (!adminAtivo) {
                            TextButton(onClick = { startActivity(FocoAdminReceiver.pedido(this@OrientacaoVpnActivity)) }) {
                                Text("Ativar proteção contra desinstalação")
                            }
                        }
                        if (adminAtivo && !sessaoAtiva) {
                            TextButton(onClick = {
                                FocoAdminReceiver.removerForaDaSessao(this@OrientacaoVpnActivity)
                                adminAtivo = false
                            }) { Text("Desativar proteção contra desinstalação") }
                        }
                        if (!bateriaIsenta) {
                            TextButton(onClick = { startActivity(IsencaoDeBateria.pedido(this@OrientacaoVpnActivity)) }) {
                                Text("Ignorar otimização da bateria")
                            }
                        } else {
                            Text("Isenção de otimização da bateria: ativa", style = MaterialTheme.typography.bodyMedium)
                        }
                    }
                }
            }
        }
    }

    private fun restaurarVpn() {
        if (!ControleGlobal.obter(this).bloqueioAtivo) return
        val pedido = VpnService.prepare(this)
        if (pedido == null) FocoVpnService.iniciar(this, 0) else consentimento.launch(pedido)
    }
}

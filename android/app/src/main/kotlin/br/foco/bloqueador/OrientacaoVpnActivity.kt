package br.foco.bloqueador

import android.content.Intent
import android.net.ConnectivityManager
import android.net.VpnService
import android.os.Bundle
import android.provider.Settings
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import br.foco.bloqueador.nucleo.DnsParticular

class OrientacaoVpnActivity : ComponentActivity() {
    private var adminAtivo by mutableStateOf(false)
    private var bateriaIsenta by mutableStateOf(false)
    private var sessaoAtiva by mutableStateOf(false)
    private var dnsEstrito by mutableStateOf<String?>(null)
    private var temaEscuro by mutableStateOf(true)
    private val consentimento = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) {
        if (it.resultCode == RESULT_OK && ControleGlobal.obter(this).bloqueioAtivo) FocoVpnService.iniciar(this, 0)
    }

    override fun onResume() {
        super.onResume()
        temaEscuro = PreferenciaTema.carregar(this)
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

    private fun alternarTema() {
        val novo = !temaEscuro
        temaEscuro = novo
        PreferenciaTema.salvar(this, novo)
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        temaEscuro = PreferenciaTema.carregar(this)
        setContent {
            TemaFoco(escuro = temaEscuro) {
                val paleta = LocalPaletaFoco.current
                Surface(modifier = Modifier.fillMaxSize(), color = paleta.fundo) {
                    Column(
                        modifier = Modifier
                            .fillMaxSize()
                            .background(paleta.fundo)
                            .safeDrawingPadding()
                            .verticalScroll(rememberScrollState())
                            .padding(horizontal = 20.dp, vertical = 20.dp),
                        verticalArrangement = Arrangement.spacedBy(12.dp),
                    ) {
                        CabecalhoFoco(
                            titulo = "VPN sempre ativa",
                            escuro = temaEscuro,
                            aoAlternarTema = ::alternarTema,
                        )

                        Surface(
                            shape = RoundedCornerShape(18.dp),
                            color = paleta.card,
                            border = BorderStroke(1.dp, paleta.borda),
                            modifier = Modifier.fillMaxWidth(),
                        ) {
                            Column(
                                modifier = Modifier.padding(16.dp),
                                verticalArrangement = Arrangement.spacedBy(8.dp),
                            ) {
                                Text(
                                    "Passo a passo no Samsung One UI",
                                    style = MaterialTheme.typography.titleMedium,
                                    fontWeight = FontWeight.SemiBold,
                                    color = paleta.texto,
                                )
                                Text(
                                    "1. Configurações → Conexões → Mais configurações de conexão → VPN.",
                                    color = paleta.secundario,
                                )
                                Text(
                                    "2. Toque na engrenagem ao lado de ${getString(R.string.app_name)}.",
                                    color = paleta.secundario,
                                )
                                Text(
                                    "3. Ative apenas \"VPN sempre ativa\".",
                                    color = paleta.texto,
                                    fontWeight = FontWeight.Medium,
                                )
                            }
                        }

                        Surface(
                            shape = RoundedCornerShape(18.dp),
                            color = paleta.avisoFundo,
                            border = BorderStroke(1.dp, paleta.bordaAviso),
                            modifier = Modifier.fillMaxWidth(),
                        ) {
                            Column(
                                modifier = Modifier.padding(16.dp),
                                verticalArrangement = Arrangement.spacedBy(6.dp),
                            ) {
                                Text(
                                    "Mantenha \"Bloquear conexões sem VPN\" DESLIGADO",
                                    style = MaterialTheme.typography.titleMedium,
                                    fontWeight = FontWeight.SemiBold,
                                    color = paleta.aviso,
                                )
                                Text(
                                    "A VPN filtra só o DNS (10.77.0.1) e desliga ao fim da sessão (R4); ligar essa opção corta a internet fora do túnel.",
                                    color = paleta.texto,
                                    style = MaterialTheme.typography.bodySmall,
                                )
                            }
                        }

                        Surface(
                            shape = RoundedCornerShape(18.dp),
                            color = paleta.card2,
                            border = BorderStroke(1.dp, paleta.borda),
                            modifier = Modifier.fillMaxWidth(),
                        ) {
                            Column(
                                modifier = Modifier.padding(16.dp),
                                verticalArrangement = Arrangement.spacedBy(6.dp),
                            ) {
                                Text(
                                    "Sobre VPNs de terceiros",
                                    style = MaterialTheme.typography.titleMedium,
                                    fontWeight = FontWeight.SemiBold,
                                    color = paleta.texto,
                                )
                                Text(
                                    "O Android aceita apenas uma VPN por vez. Se você ativar outra VPN durante a sessão, ela substitui o túnel DNS do Foco; o bloqueio de apps continua funcionando pela Acessibilidade.",
                                    color = paleta.secundario,
                                    style = MaterialTheme.typography.bodySmall,
                                )
                            }
                        }

                        DnsParticular.avisoEstrito(dnsEstrito)?.let { aviso ->
                            val texto = if (sessaoAtiva) {
                                "VPN pausada por DNS particular estrito. O Foco mantém o bloqueio de apps. " +
                                    "A VPN será retomada quando o DNS voltar a um modo compatível."
                            } else aviso
                            Surface(
                                shape = RoundedCornerShape(18.dp),
                                color = paleta.alertaFundo,
                                border = BorderStroke(1.dp, paleta.alerta.copy(alpha = 0.45f)),
                                modifier = Modifier.fillMaxWidth(),
                            ) {
                                Column(
                                    modifier = Modifier.padding(16.dp),
                                    verticalArrangement = Arrangement.spacedBy(10.dp),
                                ) {
                                    Text(texto, color = paleta.alerta, style = MaterialTheme.typography.bodySmall)
                                    if (!sessaoAtiva) {
                                        OutlinedButton(
                                            onClick = { startActivity(Intent(Settings.ACTION_WIRELESS_SETTINGS)) },
                                            shape = CircleShape,
                                            border = BorderStroke(1.dp, paleta.alerta.copy(alpha = 0.5f)),
                                            colors = ButtonDefaults.outlinedButtonColors(contentColor = paleta.texto),
                                            modifier = Modifier.fillMaxWidth(),
                                        ) {
                                            Text("Abrir configurações de DNS particular")
                                        }
                                    }
                                }
                            }
                        }

                        Surface(
                            shape = RoundedCornerShape(18.dp),
                            color = paleta.card,
                            border = BorderStroke(1.dp, paleta.borda),
                            modifier = Modifier.fillMaxWidth(),
                        ) {
                            Column(
                                modifier = Modifier.padding(16.dp),
                                verticalArrangement = Arrangement.spacedBy(10.dp),
                            ) {
                                Button(
                                    onClick = { startActivity(Intent(Settings.ACTION_VPN_SETTINGS)) },
                                    shape = CircleShape,
                                    colors = ButtonDefaults.buttonColors(
                                        containerColor = paleta.destaque,
                                        contentColor = paleta.textoDestaque,
                                    ),
                                    modifier = Modifier.fillMaxWidth().height(48.dp),
                                ) {
                                    Text("Abrir configurações de VPN", fontWeight = FontWeight.SemiBold)
                                }
                                if (sessaoAtiva && dnsEstrito == null) {
                                    OutlinedButton(
                                        onClick = ::restaurarVpn,
                                        shape = CircleShape,
                                        border = BorderStroke(1.dp, paleta.acento),
                                        colors = ButtonDefaults.outlinedButtonColors(contentColor = paleta.texto),
                                        modifier = Modifier.fillMaxWidth(),
                                    ) { Text("Reconectar VPN durante a sessão") }
                                }
                                if (!adminAtivo) {
                                    OutlinedButton(
                                        onClick = { startActivity(FocoAdminReceiver.pedido(this@OrientacaoVpnActivity)) },
                                        shape = CircleShape,
                                        border = BorderStroke(1.dp, paleta.borda),
                                        colors = ButtonDefaults.outlinedButtonColors(contentColor = paleta.texto),
                                        modifier = Modifier.fillMaxWidth(),
                                    ) {
                                        Text("Ativar proteção contra desinstalação")
                                    }
                                }
                                if (adminAtivo && !sessaoAtiva) {
                                    OutlinedButton(
                                        onClick = {
                                            FocoAdminReceiver.removerForaDaSessao(this@OrientacaoVpnActivity)
                                            adminAtivo = false
                                        },
                                        shape = CircleShape,
                                        border = BorderStroke(1.dp, paleta.borda),
                                        colors = ButtonDefaults.outlinedButtonColors(contentColor = paleta.secundario),
                                        modifier = Modifier.fillMaxWidth(),
                                    ) { Text("Desativar proteção contra desinstalação") }
                                }
                                if (!bateriaIsenta) {
                                    OutlinedButton(
                                        onClick = { startActivity(IsencaoDeBateria.pedido(this@OrientacaoVpnActivity)) },
                                        shape = CircleShape,
                                        border = BorderStroke(1.dp, paleta.borda),
                                        colors = ButtonDefaults.outlinedButtonColors(contentColor = paleta.texto),
                                        modifier = Modifier.fillMaxWidth(),
                                    ) {
                                        Text("Ignorar otimização da bateria")
                                    }
                                } else {
                                    Surface(
                                        shape = RoundedCornerShape(12.dp),
                                        color = paleta.okFundo,
                                        border = BorderStroke(1.dp, paleta.ok.copy(alpha = 0.35f)),
                                        modifier = Modifier.fillMaxWidth(),
                                    ) {
                                        Text(
                                            "Isenção de otimização da bateria: ativa",
                                            style = MaterialTheme.typography.bodyMedium,
                                            color = paleta.ok,
                                            modifier = Modifier.padding(12.dp),
                                        )
                                    }
                                }
                            }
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

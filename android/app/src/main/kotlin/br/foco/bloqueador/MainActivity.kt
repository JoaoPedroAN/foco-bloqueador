package br.foco.bloqueador

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.TextButton
import androidx.compose.material3.Text
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import br.foco.bloqueador.nucleo.Demonstracao
import br.foco.bloqueador.nucleo.ListaPadrao
import br.foco.bloqueador.nucleo.Limites
import br.foco.bloqueador.nucleo.Relogios
import br.foco.bloqueador.nucleo.RelogioMonotonicoAndroid
import br.foco.bloqueador.nucleo.RelogioRedeIndisponivel
import br.foco.bloqueador.nucleo.RelogioSistemaReal
import java.time.ZoneId
import android.content.Intent
import android.net.VpnService
import androidx.activity.result.contract.ActivityResultContracts
import br.foco.bloqueador.nucleo.ItemLista
import br.foco.bloqueador.nucleo.RepositorioLista
import br.foco.bloqueador.nucleo.TipoItem
import java.io.File

class MainActivity : ComponentActivity() {
    private var minutosPendentes = 0

    private val consentimentoVpn = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) {
        if (it.resultCode == RESULT_OK && minutosPendentes > 0) FocoVpnService.iniciar(this, minutosPendentes)
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        tratarPedidoDeDesenvolvimento(intent)
        if (BuildConfig.EH_DEV && intent?.getBooleanExtra("orientar_vpn", false) == true) abrirOrientacao()
    }

    /**
     * SÓ NO BUILD DEV (a interface real é o A06): `am start ... --ei sessao_min 1 --es bloquear_extra instagram.com --es bloquear_pacote br.foco.alvo`
     * grava os domínios extras na lista e inicia a sessão. Serve para a prova do emulador; o prod ignora estes extras.
     */
    private fun tratarPedidoDeDesenvolvimento(i: Intent?) {
        if (!BuildConfig.EH_DEV) return
        if (i?.getBooleanExtra("remover_admin_dev", false) == true) {
            FocoAdminReceiver.removerForaDaSessao(this)
        }
        val minutos = i?.getIntExtra("sessao_min", 0) ?: 0
        if (minutos <= 0) return
        val extras = i?.getStringExtra("bloquear_extra")?.split(',')?.mapNotNull { ItemLista.criar(TipoItem.DOMINIO, it) }.orEmpty() +
            i?.getStringExtra("bloquear_pacote")?.split(',')?.mapNotNull { ItemLista.criar(TipoItem.PACOTE_ANDROID, it) }.orEmpty()
        if (extras.isNotEmpty()) {
            val repo = RepositorioLista(File(filesDir, "lista.json"))
            repo.salvar(extras.fold(repo.carregar() ?: ListaPadrao.atual) { l, item -> l.comItem(item) })
        }
        minutosPendentes = minutos
        if (FocoVpnService.usaDnsParticularEstrito(this)) {
            FocoVpnService.iniciar(this, minutos)
            abrirOrientacao()
            return
        }
        val precisa = VpnService.prepare(this)
        if (precisa == null) FocoVpnService.iniciar(this, minutos) else consentimentoVpn.launch(precisa)
    }

    private fun abrirOrientacao() {
        startActivity(Intent(this, OrientacaoVpnActivity::class.java))
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        tratarPedidoDeDesenvolvimento(intent)
        if (BuildConfig.EH_DEV && intent?.getBooleanExtra("orientar_vpn", false) == true) abrirOrientacao()
        setContent {
            MaterialTheme {
                Surface(modifier = Modifier.fillMaxSize()) {
                    TelaInicial { abrirOrientacao() }
                }
            }
        }
    }
}

@androidx.compose.runtime.Composable
fun TelaInicial(abrirOrientacao: () -> Unit) {
    Column(
        modifier = Modifier.fillMaxSize().padding(24.dp),
        verticalArrangement = Arrangement.Center,
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Text(Fundacao.TITULO, style = MaterialTheme.typography.displayLarge)
        Text(
            if (BuildConfig.EH_DEV) "Versão de desenvolvimento" else "Bloqueador de distrações",
            style = MaterialTheme.typography.bodyLarge,
        )
        TextButton(onClick = abrirOrientacao) { Text("VPN sempre ativa") }
        if (BuildConfig.EH_DEV) {
            // Demonstração do motor do A01 (só no build dev): sessão e lista de verdade, sem botão de parar.
            val linhas = androidx.compose.runtime.remember {
                Demonstracao.executar(
                    Relogios(RelogioMonotonicoAndroid(), RelogioSistemaReal(), RelogioRedeIndisponivel()),
                    ListaPadrao.atual, Limites.atual, ZoneId.systemDefault(),
                )
            }
            Text("Demonstração do motor (A01)", style = MaterialTheme.typography.titleMedium, modifier = Modifier.padding(top = 32.dp))
            linhas.forEach { Text(it, style = MaterialTheme.typography.bodyMedium, modifier = Modifier.padding(top = 6.dp)) }
        }
    }
}

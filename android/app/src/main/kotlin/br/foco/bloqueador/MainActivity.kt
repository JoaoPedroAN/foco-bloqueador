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

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent {
            MaterialTheme {
                Surface(modifier = Modifier.fillMaxSize()) {
                    TelaInicial()
                }
            }
        }
    }
}

@androidx.compose.runtime.Composable
fun TelaInicial() {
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

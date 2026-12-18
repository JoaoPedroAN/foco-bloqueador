package br.foco.bloqueador

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import br.foco.bloqueador.nucleo.ItemLista
import br.foco.bloqueador.nucleo.Limites
import br.foco.bloqueador.nucleo.ListaBloqueio
import br.foco.bloqueador.nucleo.TipoItem
import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.Locale

internal enum class PermissaoPainel(val nome: String) {
    VPN("VPN"),
    ACESSIBILIDADE("Acessibilidade"),
    ADMIN("Administrador do dispositivo"),
    BATERIA("Isenção de bateria"),
    RESTRITAS("Configurações restritas"),
}

internal data class EstadoPainel(
    val permissoes: Map<PermissaoPainel, Boolean?> = emptyMap(),
    val lista: ListaBloqueio = ListaBloqueio(),
    val segundosRestantes: Long? = null,
    val inicioDisponivel: Boolean = true,
    val inicioIndisponivelMotivo: String? = null,
    val detalhes: String? = null,
)

@Composable
internal fun PainelFoco(
    estado: EstadoPainel,
    agora: () -> Instant,
    fuso: ZoneId,
    aoAbrirPermissao: (PermissaoPainel) -> Unit,
    aoConfirmar: (Int) -> Unit,
    aoAdicionar: (ItemLista) -> String?,
    aoAlterarGrupo: (String, Boolean) -> String?,
    aoRemover: (String, ItemLista) -> String?,
    abrirOrientacaoVpn: (() -> Unit)? = null,
) {
    val ativa = estado.segundosRestantes != null
    val limites = Limites.atual
    val minima = limites.minima.toMinutes()
    val maxima = limites.maxima.toMinutes()
    var duracao by rememberSaveable { mutableStateOf("") }
    var minutosConfirmar by rememberSaveable { mutableStateOf<Int?>(null) }
    var fimConfirmar by rememberSaveable { mutableStateOf("") }
    var entrada by rememberSaveable { mutableStateOf("") }
    var pacote by rememberSaveable { mutableStateOf(false) }
    var mensagem by rememberSaveable { mutableStateOf<String?>(null) }
    val minutos = duracao.toIntOrNull()?.takeIf { it.toLong() in minima..maxima }

    Column(
        Modifier.safeDrawingPadding().verticalScroll(rememberScrollState()).padding(horizontal = 20.dp, vertical = 24.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        Text("Foco", style = MaterialTheme.typography.headlineLarge)
        estado.segundosRestantes?.let { restante ->
            Text("Sessão em andamento", style = MaterialTheme.typography.titleLarge)
            Text(
                String.format(Locale.ROOT, "%02d:%02d:%02d", restante / 3600, restante / 60 % 60, restante % 60),
                style = MaterialTheme.typography.displayMedium,
            )
        }
        if (!ativa) {
            Text("Sessão de foco", style = MaterialTheme.typography.titleLarge)
            val atalhos = if (BuildConfig.EH_DEV) listOf(1, 3, 5) else listOf(25, 50, 90, 120)
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                atalhos.forEach { tempo ->
                    FilterChip(
                        selected = minutos == tempo,
                        onClick = { duracao = tempo.toString() },
                        label = { Text("$tempo min") },
                    )
                }
            }
            OutlinedTextField(
                value = duracao,
                onValueChange = { duracao = it.filter(Char::isDigit).take(3) },
                label = { Text("Duração em minutos") },
                supportingText = { Text("De $minima a $maxima minutos") },
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                singleLine = true,
                modifier = Modifier.fillMaxWidth().testTag("duracao"),
            )
            Button(enabled = minutos != null, onClick = {
                minutos?.let {
                    fimConfirmar = DateTimeFormatter.ofPattern("HH:mm").format(agora().plusSeconds(it * 60L).atZone(fuso))
                    minutosConfirmar = it
                }
            }) { Text("Revisar sessão") }
            estado.inicioIndisponivelMotivo?.let { Text(it, color = MaterialTheme.colorScheme.error) }
        }
        HorizontalDivider()
        Text("Permissões", style = MaterialTheme.typography.titleLarge)
        estado.permissoes.forEach { (permissao, concedida) ->
            val rotulo = when (concedida) {
                true -> "concluído"
                false -> "pendente"
                null -> "verificar se necessário"
            }
            TextButton(onClick = { aoAbrirPermissao(permissao) }, enabled = !ativa && concedida != true) {
                val cor = when (concedida) {
                    true -> Color(0xFF166534)
                    false -> MaterialTheme.colorScheme.error
                    null -> MaterialTheme.colorScheme.onSurfaceVariant
                }
                Text("${permissao.nome}: $rotulo", color = cor)
            }
        }
        abrirOrientacaoVpn?.let { abrir ->
            TextButton(onClick = abrir) { Text("VPN sempre ativa") }
        }
        estado.detalhes?.let { Text(it, color = MaterialTheme.colorScheme.error) }
        HorizontalDivider()
        Text("Lista de bloqueio", style = MaterialTheme.typography.titleLarge)
        if (ativa) Text("Durante a sessão, você pode adicionar itens à lista.")
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            FilterChip(selected = !pacote, onClick = { pacote = false }, label = { Text("Domínio") })
            FilterChip(selected = pacote, onClick = { pacote = true }, label = { Text("Pacote Android") })
        }
        OutlinedTextField(
            value = entrada,
            onValueChange = { entrada = it },
            label = { Text("Domínio ou pacote Android") },
            singleLine = true,
            modifier = Modifier.fillMaxWidth().testTag("item"),
        )
        Button(enabled = entrada.isNotBlank(), onClick = {
            val item = ItemLista.criar(if (pacote) TipoItem.PACOTE_ANDROID else TipoItem.DOMINIO, entrada)
            if (item == null) {
                mensagem = "Digite um domínio ou pacote Android válido."
            } else {
                mensagem = aoAdicionar(item)
                if (mensagem == null) entrada = ""
            }
        }) { Text("Adicionar") }
        mensagem?.let { Text(it, color = MaterialTheme.colorScheme.error) }
        estado.lista.grupos.forEach { grupo ->
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                Text(grupo.nome.ifBlank { grupo.id }, Modifier.weight(1f), style = MaterialTheme.typography.titleMedium)
                Switch(
                    checked = grupo.ativo,
                    onCheckedChange = { mensagem = aoAlterarGrupo(grupo.id, it) },
                    enabled = !ativa,
                    modifier = Modifier.semantics { contentDescription = grupo.nome.ifBlank { grupo.id } },
                )
            }
            val itens = grupo.dominios.map { ItemLista(TipoItem.DOMINIO, it) } +
                grupo.pacotesAndroid.map { ItemLista(TipoItem.PACOTE_ANDROID, it) }
            itens.forEach { item ->
                TextButton(onClick = { mensagem = aoRemover(grupo.id, item) }, enabled = !ativa) {
                    Text("Remover ${item.valor}")
                }
            }
        }
    }

    minutosConfirmar?.takeUnless { ativa }?.let { confirmar ->
        AlertDialog(
            onDismissRequest = { minutosConfirmar = null },
            title = { Text("Confirmar sessão") },
            text = { Text("Não será possível parar até $fimConfirmar. Confirmar?") },
            confirmButton = {
                TextButton(enabled = estado.inicioDisponivel, onClick = {
                    minutosConfirmar = null
                    aoConfirmar(confirmar)
                }) { Text("Confirmar") }
            },
            dismissButton = { TextButton(onClick = { minutosConfirmar = null }) { Text("Cancelar") } },
        )
    }
}

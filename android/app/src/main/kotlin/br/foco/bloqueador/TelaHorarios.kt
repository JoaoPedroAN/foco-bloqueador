package br.foco.bloqueador

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import br.foco.bloqueador.nucleo.*
import java.time.*
import java.time.format.DateTimeFormatter
import java.util.Locale
import kotlinx.coroutines.delay

private fun hora(min: Int) = String.format(Locale.ROOT, "%02d:%02d", min / 60, min % 60)
private fun minuto(s: String) = runCatching {
    require(s.matches(Regex("[0-2][0-9]:[0-5][0-9]")))
    LocalTime.parse(s).toSecondOfDay() / 60
}.getOrNull()

@Composable
internal fun TelaHorarios(controle: ControleSessao, painel: EstadoPainel, voltar: () -> Unit) {
    BackHandler(onBack = voltar)
    val ctx = LocalContext.current
    var agenda by remember { mutableStateOf(controle.agenda()) }
    var inicio by remember { mutableStateOf("22:00") }
    var fim by remember { mutableStateOf("06:00") }
    var edicao by remember { mutableStateOf<Int?>(null) }
    val semana = listOf("Seg", "Ter", "Qua", "Qui", "Sex", "Sáb", "Dom")
    var dias by remember { mutableStateOf((1..7).toSet()) }
    var mensagem by remember { mutableStateOf("") }
    val data = DateTimeFormatter.ofPattern("dd/MM HH:mm").withZone(ZoneId.systemDefault())
    LaunchedEffect(Unit) {
        while (true) {
            delay(1000)
            agenda = controle.agenda()
        }
    }
    fun salvar(nova: List<Horario>?) {
        if (nova != null && nova.any { it.ligado } && !controle.janelaAtiva &&
            (!painel.inicioDisponivel || !AgendaAndroid.permitido(ctx))
        ) {
            mensagem = painel.inicioIndisponivelMotivo ?: "Autorize os alarmes exatos no painel."
            return
        }
        if (!controle.salvarAgenda(nova)) {
            mensagem = if (controle.janelaAtiva) "Não é possível reduzir a proteção durante a janela."
                else "Não foi possível salvar. Deixe um intervalo livre na semana e tente de novo."
            return
        }
        edicao = null
        agenda = controle.agenda()
        AgendaAndroid.verificar(ctx)
        mensagem = if (nova == null) "Mudança cancelada." else "Horários salvos."
    }

    Column(Modifier.safeDrawingPadding().verticalScroll(rememberScrollState()).padding(20.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp)) {
        TextButton(onClick = voltar) { Text("Voltar ao painel") }
        Text("Horários", style = MaterialTheme.typography.headlineLarge)
        Text("A mesma lista vale em todos os horários. Reduções só entram em vigor após 24 horas e são recusadas durante a janela.")
        if (!AgendaAndroid.permitido(ctx)) Text("Alarmes exatos pendentes. O início pode atrasar.", color = MaterialTheme.colorScheme.error)
        painel.inicioIndisponivelMotivo?.let { Text(it) }
        agenda.aplica?.let {
            Text("Vale a partir de " + data.format(it), style = MaterialTheme.typography.titleMedium)
            TextButton(onClick = { salvar(null) }) { Text("Cancelar mudança") }
        }
        if (mensagem.isNotEmpty()) Text(mensagem)
        for ((i, h) in agenda.regras.withIndex()) {
            HorizontalDivider()
            Text(h.dias.sorted().joinToString(" ") { semana[it - 1] })
            Row(horizontalArrangement = Arrangement.spacedBy(16.dp)) {
                Text(hora(h.inicio) + " – " + hora(h.fim), style = MaterialTheme.typography.titleLarge)
                Switch(checked = h.ligado, enabled = agenda.aplica == null, onCheckedChange = {
                    salvar(agenda.regras.toMutableList().apply { set(i, h.copy(ligado = it)) })
                })
            }
            Row {
                TextButton(enabled = agenda.aplica == null, onClick = {
                    edicao = i
                    dias = h.dias
                    inicio = hora(h.inicio)
                    fim = hora(h.fim)
                }) { Text("Editar") }
                TextButton(enabled = agenda.aplica == null, onClick = {
                    salvar(agenda.regras.filterIndexed { j, _ -> j != i })
                }) { Text("Apagar") }
            }
        }
        if (agenda.aplica == null) {
            HorizontalDivider()
            Text(if (edicao == null) "Novo horário" else "Editar horário", style = MaterialTheme.typography.titleLarge)
            for (grupo in semana.indices.chunked(4)) Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                for (i in grupo) FilterChip(selected = i + 1 in dias, onClick = {
                    dias = if (i + 1 in dias) dias - (i + 1) else dias + (i + 1)
                }, label = { Text(semana[i]) })
            }
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                OutlinedTextField(inicio, { inicio = it }, Modifier.weight(1f), label = { Text("Início") }, singleLine = true)
                OutlinedTextField(fim, { fim = it }, Modifier.weight(1f), label = { Text("Fim") }, singleLine = true)
            }
            Text("Use HH:mm. De 5 minutos a 12 horas, inclusive após a meia-noite.")
            Button(onClick = {
                val i = edicao
                val regra = Horario(dias, minuto(inicio) ?: -1, minuto(fim) ?: -1,
                    i?.let { agenda.regras[it].ligado } ?: true)
                if (!regra.valido) mensagem = "Revise os dias, o formato e a duração."
                else salvar(agenda.regras.toMutableList().apply { if (i == null) add(regra) else set(i, regra) })
            }) { Text("Salvar horário") }
            if (edicao != null) TextButton(onClick = { edicao = null }) { Text("Cancelar edição") }
        }
    }
}

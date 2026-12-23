package br.foco.bloqueador

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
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
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import br.foco.bloqueador.nucleo.ControleSessao
import br.foco.bloqueador.nucleo.Horario
import java.time.LocalTime
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.Locale
import kotlinx.coroutines.delay

private fun hora(min: Int) = String.format(Locale.ROOT, "%02d:%02d", min / 60, min % 60)
private fun minuto(s: String) = runCatching {
    require(s.matches(Regex("[0-2][0-9]:[0-5][0-9]")))
    LocalTime.parse(s).toSecondOfDay() / 60
}.getOrNull()

@Composable
internal fun TelaHorarios(
    controle: ControleSessao,
    painel: EstadoPainel,
    escuro: Boolean = true,
    aoAlternarTema: () -> Unit = {},
    voltar: () -> Unit,
) {
    BackHandler(onBack = voltar)
    val paleta = LocalPaletaFoco.current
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
        val erro = controle.salvarAgendaDetalhado(nova)
        if (erro != null) {
            mensagem = erro
            return
        }
        edicao = null
        agenda = controle.agenda()
        AgendaAndroid.verificar(ctx)
        mensagem = if (nova == null) "Mudança cancelada." else "Horários salvos."
    }

    val coresDia = FilterChipDefaults.filterChipColors(
        containerColor = paleta.card2,
        labelColor = paleta.texto,
        selectedContainerColor = paleta.destaque,
        selectedLabelColor = paleta.textoDestaque,
    )

    Column(
        Modifier
            .fillMaxSize()
            .background(paleta.fundo)
            .safeDrawingPadding()
            .verticalScroll(rememberScrollState())
            .padding(20.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        CabecalhoFoco(
            titulo = "Horários",
            escuro = escuro,
            aoAlternarTema = aoAlternarTema,
        )
        OutlinedButton(
            onClick = voltar,
            shape = CircleShape,
            border = BorderStroke(1.dp, paleta.borda),
            colors = ButtonDefaults.outlinedButtonColors(
                containerColor = paleta.card,
                contentColor = paleta.texto,
            ),
            contentPadding = PaddingValues(horizontal = 18.dp, vertical = 8.dp),
        ) {
            Text("Voltar ao painel", fontWeight = FontWeight.SemiBold)
        }
        Surface(
            shape = RoundedCornerShape(16.dp),
            color = paleta.avisoFundo,
            border = BorderStroke(1.dp, paleta.bordaAviso),
            modifier = Modifier.fillMaxWidth(),
        ) {
            Text(
                "A mesma lista vale em todos os horários. Regra de segurança: deixe pelo menos 30 minutos livres seguidos a cada 24 horas para edição e desinstalação. Reduções só entram em vigor após 24 horas e são recusadas durante a janela.",
                color = paleta.aviso,
                style = MaterialTheme.typography.bodySmall,
                modifier = Modifier.padding(14.dp),
            )
        }
        if (controle.agendaLegadaEmQuarentena) {
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = paleta.alertaFundo,
                border = BorderStroke(1.dp, paleta.alerta.copy(alpha = 0.45f)),
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text(
                    "Os horários antigos sem janela mínima de 30 minutos livres a cada 24 horas foram zerados em segurança para evitar travamento permanente. Cadastre novamente deixando uma janela livre.",
                    color = paleta.alerta,
                    style = MaterialTheme.typography.bodySmall,
                    modifier = Modifier.padding(12.dp),
                )
            }
        }
        if (!AgendaAndroid.permitido(ctx)) {
            Surface(
                shape = RoundedCornerShape(12.dp),
                color = paleta.alertaFundo,
                border = BorderStroke(1.dp, paleta.alerta.copy(alpha = 0.4f)),
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text(
                    "Alarmes exatos pendentes. O início pode atrasar.",
                    color = paleta.alerta,
                    style = MaterialTheme.typography.bodySmall,
                    modifier = Modifier.padding(12.dp),
                )
            }
        }
        painel.inicioIndisponivelMotivo?.let {
            Text(it, color = paleta.secundario, style = MaterialTheme.typography.bodySmall)
        }
        agenda.aplica?.let {
            Surface(
                shape = RoundedCornerShape(18.dp),
                color = paleta.card,
                border = BorderStroke(1.dp, paleta.bordaAviso),
                modifier = Modifier.fillMaxWidth(),
            ) {
                Column(
                    modifier = Modifier.padding(16.dp),
                    verticalArrangement = Arrangement.spacedBy(8.dp),
                ) {
                    Text(
                        "Vale a partir de " + data.format(it),
                        style = MaterialTheme.typography.titleMedium,
                        color = paleta.aviso,
                    )
                    OutlinedButton(
                        onClick = { salvar(null) },
                        shape = CircleShape,
                        border = BorderStroke(1.dp, paleta.bordaAviso),
                        colors = ButtonDefaults.outlinedButtonColors(contentColor = paleta.texto),
                    ) {
                        Text("Cancelar mudança")
                    }
                }
            }
        }
        if (mensagem.isNotEmpty()) {
            Text(mensagem, color = paleta.secundario, style = MaterialTheme.typography.bodyMedium)
        }
        for ((i, h) in agenda.regras.withIndex()) {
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
                        h.dias.sorted().joinToString(" ") { semana[it - 1] },
                        style = MaterialTheme.typography.labelLarge,
                        color = paleta.secundario,
                    )
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Text(
                            hora(h.inicio) + " – " + hora(h.fim),
                            style = MaterialTheme.typography.titleLarge,
                            fontFamily = FontFamily.Monospace,
                            fontWeight = FontWeight.Bold,
                            color = paleta.texto,
                        )
                        Switch(
                            checked = h.ligado,
                            enabled = agenda.aplica == null,
                            colors = SwitchDefaults.colors(
                                checkedThumbColor = paleta.textoDestaque,
                                checkedTrackColor = paleta.destaque,
                                uncheckedThumbColor = paleta.secundario,
                                uncheckedTrackColor = paleta.card2,
                                uncheckedBorderColor = paleta.borda,
                            ),
                            onCheckedChange = {
                                salvar(agenda.regras.toMutableList().apply { set(i, h.copy(ligado = it)) })
                            },
                        )
                    }
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        TextButton(
                            enabled = agenda.aplica == null,
                            colors = ButtonDefaults.textButtonColors(
                                contentColor = paleta.acento,
                                disabledContentColor = paleta.fraco,
                            ),
                            onClick = {
                                edicao = i
                                dias = h.dias
                                inicio = hora(h.inicio)
                                fim = hora(h.fim)
                            },
                        ) { Text("Editar") }
                        TextButton(
                            enabled = agenda.aplica == null,
                            colors = ButtonDefaults.textButtonColors(
                                contentColor = paleta.alerta,
                                disabledContentColor = paleta.fraco,
                            ),
                            onClick = {
                                salvar(agenda.regras.filterIndexed { j, _ -> j != i })
                            },
                        ) { Text("Apagar") }
                    }
                }
            }
        }
        if (agenda.aplica == null) {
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
                    Text(
                        if (edicao == null) "Novo horário" else "Editar horário",
                        style = MaterialTheme.typography.titleLarge,
                        fontWeight = FontWeight.SemiBold,
                        color = paleta.texto,
                    )
                    for (grupo in semana.indices.chunked(4)) {
                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                            for (i in grupo) {
                                FilterChip(
                                    selected = i + 1 in dias,
                                    onClick = {
                                        dias = if (i + 1 in dias) dias - (i + 1) else dias + (i + 1)
                                    },
                                    shape = CircleShape,
                                    colors = coresDia,
                                    label = { Text(semana[i]) },
                                )
                            }
                        }
                    }
                    Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        OutlinedTextField(
                            inicio,
                            { inicio = it },
                            Modifier.weight(1f),
                            label = { Text("Início") },
                            shape = RoundedCornerShape(14.dp),
                            singleLine = true,
                        )
                        OutlinedTextField(
                            fim,
                            { fim = it },
                            Modifier.weight(1f),
                            label = { Text("Fim") },
                            shape = RoundedCornerShape(14.dp),
                            singleLine = true,
                        )
                    }
                    Text(
                        "Use HH:mm. De 5 minutos a 12 horas, inclusive após a meia-noite.",
                        style = MaterialTheme.typography.bodySmall,
                        color = paleta.fraco,
                    )
                    Button(
                        onClick = {
                            val i = edicao
                            val regra = Horario(
                                dias,
                                minuto(inicio) ?: -1,
                                minuto(fim) ?: -1,
                                i?.let { agenda.regras[it].ligado } ?: true,
                            )
                            if (!regra.valido) mensagem = "Revise os dias, o formato e a duração."
                            else salvar(agenda.regras.toMutableList().apply { if (i == null) add(regra) else set(i, regra) })
                        },
                        shape = CircleShape,
                        colors = ButtonDefaults.buttonColors(
                            containerColor = paleta.destaque,
                            contentColor = paleta.textoDestaque,
                        ),
                        modifier = Modifier.fillMaxWidth().height(48.dp),
                    ) { Text("Salvar horário", fontWeight = FontWeight.SemiBold) }
                    if (edicao != null) {
                        OutlinedButton(
                            onClick = { edicao = null },
                            shape = CircleShape,
                            border = BorderStroke(1.dp, paleta.borda),
                            colors = ButtonDefaults.outlinedButtonColors(contentColor = paleta.secundario),
                            modifier = Modifier.fillMaxWidth(),
                        ) { Text("Cancelar edição") }
                    }
                }
            }
        }
    }
}

package br.foco.bloqueador

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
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
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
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
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import br.foco.bloqueador.nucleo.ClassificadorPornografia
import br.foco.bloqueador.nucleo.ControleSessao
import br.foco.bloqueador.nucleo.DecisorDeApps
import br.foco.bloqueador.nucleo.DecisorDeConfiguracoes
import br.foco.bloqueador.nucleo.LimitesCota
import br.foco.bloqueador.nucleo.RegraCota
import br.foco.bloqueador.nucleo.ResumoItemCota
import br.foco.bloqueador.nucleo.TipoAlvoCota
import java.util.Locale
import kotlinx.coroutines.delay

internal fun formatarTempoCota(segundos: Long): String {
    val s = segundos.coerceAtLeast(0L)
    val h = s / 3600L
    val m = (s % 3600L) / 60L
    val seg = s % 60L
    return if (h > 0L) {
        String.format(Locale.ROOT, "%d:%02d:%02d", h, m, seg)
    } else {
        String.format(Locale.ROOT, "%02d:%02d", m, seg)
    }
}

private fun rotuloTipoCota(tipo: TipoAlvoCota): String = when (tipo) {
    TipoAlvoCota.GRUPO -> "Grupo"
    TipoAlvoCota.DOMINIO -> "Site"
    TipoAlvoCota.PACOTE -> "App"
    TipoAlvoCota.PROCESSO -> "Processo"
}

@Composable
internal fun TelaCotas(
    controle: ControleSessao,
    escuro: Boolean = true,
    aoAlternarTema: () -> Unit = {},
    voltar: () -> Unit,
) {
    BackHandler(onBack = voltar)
    val paleta = LocalPaletaFoco.current
    var cotas by remember { mutableStateOf(controle.cotasResumo()) }
    var bloqueioAtivo by remember { mutableStateOf(controle.bloqueioAtivo) }
    var corrompida by remember { mutableStateOf(controle.corrompida) }
    var lista by remember { mutableStateOf(controle.lista()) }

    var tipoSelecionado by remember { mutableStateOf(TipoAlvoCota.GRUPO) }
    var alvoEntrada by remember { mutableStateOf("") }
    var minutosEntrada by remember { mutableStateOf("10") }
    var editandoChave by remember { mutableStateOf<String?>(null) }
    var mensagem by remember { mutableStateOf<String?>(null) }

    fun recarregar() {
        cotas = controle.cotasResumo()
        bloqueioAtivo = controle.bloqueioAtivo
        corrompida = controle.corrompida
        lista = controle.lista()
    }

    LaunchedEffect(Unit) {
        while (true) {
            delay(1_000)
            recarregar()
        }
    }

    val pornoExternos = controle.dominiosPornoExternosAtuais()
    val gruposElegiveis = lista.grupos.filter {
        !ClassificadorPornografia.ehAlvoProibidoParaCota(TipoAlvoCota.GRUPO, it.id, lista, pornoExternos)
    }
    val dominiosElegiveis = gruposElegiveis.flatMap { it.dominios }.distinct()
        .filter { !ClassificadorPornografia.ehDominioProibidoParaCota(it, pornoExternos) }
    val pacotesElegiveis = gruposElegiveis.flatMap { it.pacotesAndroid }.distinct()
        .filter {
            !ClassificadorPornografia.ehPacotePornografia(it) &&
                it !in DecisorDeApps.ESSENCIAIS &&
                !DecisorDeConfiguracoes.reconhecePacote(it)
        }

    fun regrasAtuais(): List<RegraCota> = cotas.map { RegraCota(it.tipo, it.alvo, it.minutosDiarios) }

    fun salvarListaRegras(novas: List<RegraCota>, textoSucesso: String) {
        val erro = controle.salvarCotas(novas)
        if (erro != null) {
            mensagem = erro
        } else {
            editandoChave = null
            mensagem = textoSucesso
            recarregar()
        }
    }

    val coresChip = FilterChipDefaults.filterChipColors(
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
            titulo = "Cotas diárias",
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
                text = if (bloqueioAtivo) {
                    "Novas cotas ou aumentos só fora do bloqueio; você pode usar, pausar ou reduzir cotas existentes. Pornografia tem bloqueio absoluto e nunca permite cota."
                } else {
                    "Escolha um tempo diário permitido (${LimitesCota.MINIMO_MINUTOS} a ${LimitesCota.MAXIMO_MINUTOS} min) para apps ou sites da sua lista. O saldo reinicia à meia-noite local. Pornografia tem bloqueio absoluto e nunca permite cota."
                },
                color = paleta.aviso,
                style = MaterialTheme.typography.bodySmall,
                modifier = Modifier.padding(14.dp),
            )
        }

        mensagem?.let { msg ->
            Text(msg, color = paleta.secundario, style = MaterialTheme.typography.bodyMedium)
        }

        if (cotas.isEmpty()) {
            Surface(
                shape = RoundedCornerShape(18.dp),
                color = paleta.card,
                border = BorderStroke(1.dp, paleta.borda),
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text(
                    "Nenhuma cota diária configurada.",
                    color = paleta.secundario,
                    style = MaterialTheme.typography.bodyMedium,
                    modifier = Modifier.padding(16.dp),
                )
            }
        }

        for (item in cotas) {
            CartaoItemCota(
                item = item,
                bloqueioAtivo = bloqueioAtivo,
                corrompida = corrompida,
                aoUsar = {
                    val erro = controle.ativarCota(item.tipo, item.alvo)
                    mensagem = erro ?: "Cota em uso para ${item.nomeExibicao}."
                    recarregar()
                },
                aoBloquearAgora = {
                    val erro = controle.pausarCota(item.tipo, item.alvo)
                    mensagem = erro ?: "Bloqueio retomado para ${item.nomeExibicao}."
                    recarregar()
                },
                aoEditar = {
                    editandoChave = item.chave
                    tipoSelecionado = item.tipo
                    alvoEntrada = item.alvo
                    minutosEntrada = item.minutosDiarios.toString()
                    mensagem = null
                },
                aoRemover = {
                    val restantes = regrasAtuais().filterNot { it.chave == item.chave }
                    salvarListaRegras(restantes, "Cota removida.")
                },
            )
        }

        val podeMostrarFormulario = !bloqueioAtivo || editandoChave != null
        if (podeMostrarFormulario) {
            val editando = editandoChave != null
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
                        text = when {
                            editando && bloqueioAtivo -> "Reduzir cota"
                            editando -> "Editar cota"
                            else -> "Nova cota diária"
                        },
                        style = MaterialTheme.typography.titleLarge,
                        fontWeight = FontWeight.SemiBold,
                        color = paleta.texto,
                    )

                    if (!editando) {
                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            listOf(
                                TipoAlvoCota.GRUPO to "Grupo",
                                TipoAlvoCota.DOMINIO to "Site",
                                TipoAlvoCota.PACOTE to "App",
                            ).forEach { (tipo, rotulo) ->
                                FilterChip(
                                    selected = tipoSelecionado == tipo,
                                    onClick = {
                                        tipoSelecionado = tipo
                                        alvoEntrada = ""
                                    },
                                    label = { Text(rotulo) },
                                    shape = CircleShape,
                                    colors = coresChip,
                                )
                            }
                        }

                        when (tipoSelecionado) {
                            TipoAlvoCota.GRUPO -> {
                                if (gruposElegiveis.isEmpty()) {
                                    Text(
                                        "Nenhum grupo elegível na lista.",
                                        style = MaterialTheme.typography.bodySmall,
                                        color = paleta.secundario,
                                    )
                                } else {
                                    gruposElegiveis.chunked(2).forEach { linha ->
                                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                            linha.forEach { g ->
                                                FilterChip(
                                                    selected = alvoEntrada == g.id,
                                                    onClick = { alvoEntrada = g.id },
                                                    label = { Text(g.nome.ifBlank { g.id }) },
                                                    shape = CircleShape,
                                                    colors = coresChip,
                                                )
                                            }
                                        }
                                    }
                                }
                            }
                            TipoAlvoCota.DOMINIO -> {
                                dominiosElegiveis.take(6).chunked(2).forEach { linha ->
                                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                        linha.forEach { d ->
                                            FilterChip(
                                                selected = alvoEntrada == d,
                                                onClick = { alvoEntrada = d },
                                                label = { Text(d) },
                                                shape = CircleShape,
                                                colors = coresChip,
                                            )
                                        }
                                    }
                                }
                                OutlinedTextField(
                                    value = alvoEntrada,
                                    onValueChange = { alvoEntrada = it },
                                    label = { Text("Site (ex.: reddit.com)") },
                                    singleLine = true,
                                    shape = RoundedCornerShape(14.dp),
                                    modifier = Modifier.fillMaxWidth(),
                                )
                            }
                            TipoAlvoCota.PACOTE, TipoAlvoCota.PROCESSO -> {
                                pacotesElegiveis.take(4).forEach { pkg ->
                                    FilterChip(
                                        selected = alvoEntrada == pkg,
                                        onClick = { alvoEntrada = pkg },
                                        label = { Text(pkg) },
                                        shape = CircleShape,
                                        colors = coresChip,
                                    )
                                }
                                OutlinedTextField(
                                    value = alvoEntrada,
                                    onValueChange = { alvoEntrada = it },
                                    label = { Text("Pacote Android (ex.: com.instagram.android)") },
                                    singleLine = true,
                                    shape = RoundedCornerShape(14.dp),
                                    modifier = Modifier.fillMaxWidth(),
                                )
                            }
                        }
                    } else {
                        Text(
                            "${rotuloTipoCota(tipoSelecionado)}: $alvoEntrada",
                            style = MaterialTheme.typography.titleMedium,
                            color = paleta.secundario,
                        )
                    }

                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        listOf(5, 10, 15, 30).forEach { preset ->
                            FilterChip(
                                selected = minutosEntrada == preset.toString(),
                                onClick = { minutosEntrada = preset.toString() },
                                label = { Text("$preset min") },
                                shape = CircleShape,
                                colors = coresChip,
                            )
                        }
                    }

                    OutlinedTextField(
                        value = minutosEntrada,
                        onValueChange = { minutosEntrada = it.filter(Char::isDigit).take(3) },
                        label = { Text("Minutos por dia (${LimitesCota.MINIMO_MINUTOS} a ${LimitesCota.MAXIMO_MINUTOS})") },
                        keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                        singleLine = true,
                        shape = RoundedCornerShape(14.dp),
                        modifier = Modifier.fillMaxWidth(),
                    )

                    Button(
                        enabled = alvoEntrada.isNotBlank() && minutosEntrada.toIntOrNull() != null,
                        onClick = {
                            val min = minutosEntrada.toIntOrNull() ?: -1
                            val nova = RegraCota(tipoSelecionado, alvoEntrada.trim(), min)
                            val atual = regrasAtuais()
                            val listaAtualizada = if (editandoChave != null) {
                                atual.map { if (it.chave == editandoChave) nova else it }
                            } else {
                                atual + nova
                            }
                            salvarListaRegras(
                                listaAtualizada,
                                if (editandoChave != null) "Cota atualizada." else "Cota salva.",
                            )
                        },
                        shape = CircleShape,
                        colors = ButtonDefaults.buttonColors(
                            containerColor = paleta.destaque,
                            contentColor = paleta.textoDestaque,
                            disabledContainerColor = paleta.card2,
                            disabledContentColor = paleta.fraco,
                        ),
                        modifier = Modifier.fillMaxWidth().height(48.dp),
                    ) {
                        Text(
                            if (editando && bloqueioAtivo) "Salvar redução" else "Salvar cota",
                            fontWeight = FontWeight.SemiBold,
                        )
                    }

                    if (editando) {
                        OutlinedButton(
                            onClick = {
                                editandoChave = null
                                alvoEntrada = ""
                                minutosEntrada = "10"
                            },
                            shape = CircleShape,
                            border = BorderStroke(1.dp, paleta.borda),
                            colors = ButtonDefaults.outlinedButtonColors(contentColor = paleta.secundario),
                            modifier = Modifier.fillMaxWidth(),
                        ) {
                            Text("Desfazer edição")
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun CartaoItemCota(
    item: ResumoItemCota,
    bloqueioAtivo: Boolean,
    corrompida: Boolean,
    aoUsar: () -> Unit,
    aoBloquearAgora: () -> Unit,
    aoEditar: () -> Unit,
    aoRemover: () -> Unit,
) {
    val paleta = LocalPaletaFoco.current
    val totalSeg = (item.minutosDiarios.toLong() * 60L).coerceAtLeast(1L)
    val fracaoRestante = (item.restanteSegundos.toFloat() / totalSeg.toFloat()).coerceIn(0f, 1f)

    Surface(
        shape = RoundedCornerShape(18.dp),
        color = paleta.card,
        border = BorderStroke(1.dp, if (item.emUso) paleta.acento else paleta.borda),
        modifier = Modifier.fillMaxWidth(),
    ) {
        Column(
            modifier = Modifier.padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = item.nomeExibicao,
                        style = MaterialTheme.typography.titleMedium,
                        fontWeight = FontWeight.SemiBold,
                        color = paleta.texto,
                    )
                    Text(
                        text = "${rotuloTipoCota(item.tipo)} · ${item.minutosDiarios} min/dia",
                        style = MaterialTheme.typography.bodySmall,
                        color = paleta.secundario,
                    )
                }
                Text(
                    text = formatarTempoCota(item.restanteSegundos),
                    fontFamily = FontFamily.Monospace,
                    fontWeight = FontWeight.Bold,
                    color = when {
                        item.emUso -> paleta.ok
                        item.restanteSegundos == 0L -> paleta.alerta
                        else -> paleta.texto
                    },
                )
            }

            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .height(6.dp)
                    .background(paleta.card2, CircleShape),
            ) {
                Box(
                    modifier = Modifier
                        .fillMaxWidth(fracaoRestante)
                        .height(6.dp)
                        .background(if (item.emUso) paleta.ok else paleta.acento, CircleShape),
                )
            }

            if (bloqueioAtivo && !corrompida) {
                when {
                    item.emUso -> {
                        OutlinedButton(
                            onClick = aoBloquearAgora,
                            shape = CircleShape,
                            border = BorderStroke(1.dp, paleta.bordaAviso),
                            colors = ButtonDefaults.outlinedButtonColors(
                                containerColor = paleta.avisoFundo,
                                contentColor = paleta.aviso,
                            ),
                            modifier = Modifier.fillMaxWidth(),
                        ) {
                            Text("Bloquear agora", fontWeight = FontWeight.SemiBold)
                        }
                    }
                    item.restanteSegundos > 0L -> {
                        Button(
                            onClick = aoUsar,
                            shape = CircleShape,
                            colors = ButtonDefaults.buttonColors(
                                containerColor = paleta.destaque,
                                contentColor = paleta.textoDestaque,
                            ),
                            modifier = Modifier.fillMaxWidth(),
                        ) {
                            Text("Usar cota", fontWeight = FontWeight.SemiBold)
                        }
                    }
                    else -> {
                        Text(
                            "Cota diária esgotada · volta amanhã",
                            style = MaterialTheme.typography.bodySmall,
                            color = paleta.alerta,
                        )
                    }
                }
            }

            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                if (!bloqueioAtivo || item.minutosDiarios > LimitesCota.MINIMO_MINUTOS) {
                    TextButton(
                        onClick = aoEditar,
                        colors = ButtonDefaults.textButtonColors(contentColor = paleta.acento),
                    ) {
                        Text(if (bloqueioAtivo) "Reduzir" else "Editar")
                    }
                }
                TextButton(
                    onClick = aoRemover,
                    colors = ButtonDefaults.textButtonColors(contentColor = paleta.alerta),
                ) {
                    Text("Remover cota")
                }
            }
        }
    }
}

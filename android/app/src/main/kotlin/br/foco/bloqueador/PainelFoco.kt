package br.foco.bloqueador

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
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
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import br.foco.bloqueador.nucleo.ClassificadorPornografia
import br.foco.bloqueador.nucleo.ItemLista
import br.foco.bloqueador.nucleo.Limites
import br.foco.bloqueador.nucleo.ListaBloqueio
import br.foco.bloqueador.nucleo.ResumoItemCota
import br.foco.bloqueador.nucleo.TipoAlvoCota
import br.foco.bloqueador.nucleo.TipoItem
import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.Locale

internal const val AVISO_AGENDA = "Não foi possível ler os horários. Revise a agenda antes de iniciar."

internal enum class PermissaoPainel(val nome: String) {
    ALARMES("Alarmes exatos"),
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
    val somenteAgenda: Boolean = false,
    val horaLocal: Boolean = false,
    val minutosParaRevisar: Int? = null,
    val cotas: List<ResumoItemCota> = emptyList(),
    val corrompida: Boolean = false,
)

internal fun impedimentoInicioPainel(
    @Suppress("UNUSED_PARAMETER") dev: Boolean,
    dnsEstrito: Boolean,
    acessibilidade: Boolean,
    vpnConferida: Boolean,
): String? = when {
    dnsEstrito -> "Altere o DNS particular para Automático ou Desativado antes da sessão."
    !acessibilidade -> "Ative a Acessibilidade do Foco antes da sessão."
    !vpnConferida -> "Confira e autorize a VPN antes de confirmar o início."
    else -> null
}

@Composable
private fun CartaoFoco(
    corFundo: Color,
    corBorda: Color,
    modifier: Modifier = Modifier,
    espacamento: Int = 12,
    conteudo: @Composable ColumnScope.() -> Unit,
) {
    Surface(
        modifier = modifier.fillMaxWidth(),
        shape = RoundedCornerShape(18.dp),
        color = corFundo,
        border = BorderStroke(1.dp, corBorda),
    ) {
        Column(
            modifier = Modifier.padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(espacamento.dp),
            content = conteudo,
        )
    }
}

@Composable
internal fun PainelFoco(
    estado: EstadoPainel,
    agora: () -> Instant,
    fuso: ZoneId,
    aoAbrirPermissao: (PermissaoPainel) -> Unit,
    aoConfirmar: (Int, Long) -> Unit,
    aoAdicionar: (ItemLista) -> String?,
    aoAlterarGrupo: (String, Boolean) -> String?,
    aoRemover: (String, ItemLista) -> String?,
    abrirOrientacaoVpn: (() -> Unit)? = null,
    abrirHorarios: (() -> Unit)? = null,
    abrirCotas: (() -> Unit)? = null,
    abrirGuia: (() -> Unit)? = null,
    aoAtivarCota: ((TipoAlvoCota, String) -> String?)? = null,
    aoPausarCota: ((TipoAlvoCota, String) -> String?)? = null,
    preverFim: (Instant, Int) -> Instant = { inicio, minutos -> inicio.plusSeconds(minutos * 60L) },
    aoExibirRevisao: () -> Unit = {},
    escuro: Boolean = true,
    aoAlternarTema: () -> Unit = {},
) {
    val paleta = LocalPaletaFoco.current
    val ativa = estado.segundosRestantes != null
    val limites = Limites.atual
    val minima = limites.minima.toMinutes()
    val maxima = limites.maxima.toMinutes()
    var duracao by rememberSaveable { mutableStateOf("") }
    var minutosConfirmar by remember { mutableStateOf<Int?>(null) }
    var fimConfirmar by remember { mutableStateOf<Long?>(null) }
    var orientarVpn by rememberSaveable { mutableStateOf(false) }
    val formatoHora = DateTimeFormatter.ofPattern("HH:mm").withZone(fuso)
    fun calcularMinutoFim(minutos: Int): Long = Math.floorDiv(preverFim(agora(), minutos).epochSecond, 60L)
    var entrada by rememberSaveable { mutableStateOf("") }
    var pacote by rememberSaveable { mutableStateOf(false) }
    var mensagem by rememberSaveable { mutableStateOf<String?>(null) }
    val minutos = duracao.toIntOrNull()?.takeIf { it.toLong() in minima..maxima }
    val podeIniciar = !ativa || estado.somenteAgenda
    LaunchedEffect(estado.minutosParaRevisar, podeIniciar) {
        if (!podeIniciar) {
            minutosConfirmar = null
        } else {
            estado.minutosParaRevisar?.let {
                fimConfirmar = calcularMinutoFim(it)
                minutosConfirmar = it
                aoExibirRevisao()
            }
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
            .padding(horizontal = 20.dp, vertical = 20.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        CabecalhoFoco(
            titulo = "Foco",
            escuro = escuro,
            aoAlternarTema = aoAlternarTema,
        )

        estado.segundosRestantes?.let { restante ->
            CartaoFoco(corFundo = paleta.card, corBorda = paleta.borda, espacamento = 12) {
                Column(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalAlignment = Alignment.CenterHorizontally,
                    verticalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    Surface(
                        shape = CircleShape,
                        color = paleta.okFundo,
                        border = BorderStroke(1.dp, paleta.ok.copy(alpha = 0.4f)),
                    ) {
                        Row(
                            modifier = Modifier.padding(horizontal = 12.dp, vertical = 6.dp),
                            horizontalArrangement = Arrangement.spacedBy(8.dp),
                            verticalAlignment = Alignment.CenterVertically,
                        ) {
                            Box(
                                modifier = Modifier
                                    .size(8.dp)
                                    .background(paleta.ok, CircleShape),
                            )
                            Text(
                                text = "Bloqueio ativo",
                                color = paleta.ok,
                                style = MaterialTheme.typography.labelMedium,
                                fontWeight = FontWeight.SemiBold,
                            )
                        }
                    }
                    Text(
                        text = "Sessão em andamento",
                        style = MaterialTheme.typography.titleMedium,
                        color = paleta.secundario,
                    )
                    Box(
                        modifier = Modifier.size(204.dp),
                        contentAlignment = Alignment.Center,
                    ) {
                        val progresso = (restante.toFloat() / (maxima * 60f)).coerceIn(0.08f, 1f)
                        Canvas(modifier = Modifier.fillMaxSize()) {
                            val traco = 10.dp.toPx()
                            val diametro = size.minDimension - traco
                            val topLeft = Offset((size.width - diametro) / 2f, (size.height - diametro) / 2f)
                            val tamanhoArco = Size(diametro, diametro)
                            drawArc(
                                color = paleta.card2,
                                startAngle = 0f,
                                sweepAngle = 360f,
                                useCenter = false,
                                topLeft = topLeft,
                                size = tamanhoArco,
                                style = Stroke(width = traco),
                            )
                            drawArc(
                                color = paleta.acento,
                                startAngle = -90f,
                                sweepAngle = 360f * progresso,
                                useCenter = false,
                                topLeft = topLeft,
                                size = tamanhoArco,
                                style = Stroke(width = traco, cap = StrokeCap.Round),
                            )
                        }
                        Text(
                            String.format(Locale.ROOT, "%02d:%02d:%02d", restante / 3600, restante / 60 % 60, restante % 60),
                            modifier = Modifier.testTag("contagem"),
                            color = paleta.texto,
                            fontFamily = FontFamily.Monospace,
                            fontWeight = FontWeight.Bold,
                            fontSize = 28.sp,
                            maxLines = 1,
                            softWrap = false,
                        )
                    }
                    Text(
                        text = "O bloqueio permanece ativo até o término do prazo.",
                        style = MaterialTheme.typography.bodySmall,
                        color = paleta.fraco,
                    )
                }
            }
        }

        if (abrirHorarios != null || abrirCotas != null || abrirGuia != null) {
            val precisaConfigurar = estado.permissoes[PermissaoPainel.ACESSIBILIDADE] == false ||
                estado.permissoes[PermissaoPainel.VPN] == false
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                if (abrirHorarios != null || abrirCotas != null) {
                    Row(
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        abrirHorarios?.let { abrir ->
                            OutlinedButton(
                                onClick = abrir,
                                shape = CircleShape,
                                border = BorderStroke(1.dp, paleta.borda),
                                colors = ButtonDefaults.outlinedButtonColors(
                                    containerColor = paleta.card,
                                    contentColor = paleta.texto,
                                ),
                                contentPadding = PaddingValues(horizontal = 18.dp, vertical = 10.dp),
                            ) {
                                Text("Horários", fontWeight = FontWeight.SemiBold)
                            }
                        }
                        abrirCotas?.let { abrir ->
                            OutlinedButton(
                                onClick = abrir,
                                shape = CircleShape,
                                border = BorderStroke(1.dp, paleta.borda),
                                colors = ButtonDefaults.outlinedButtonColors(
                                    containerColor = paleta.card,
                                    contentColor = paleta.texto,
                                ),
                                contentPadding = PaddingValues(horizontal = 18.dp, vertical = 10.dp),
                            ) {
                                Text("Cotas", fontWeight = FontWeight.SemiBold)
                            }
                        }
                    }
                }
                abrirGuia?.let { abrir ->
                    OutlinedButton(
                        onClick = abrir,
                        shape = CircleShape,
                        border = BorderStroke(1.dp, if (precisaConfigurar) paleta.bordaAviso else paleta.borda),
                        colors = ButtonDefaults.outlinedButtonColors(
                            containerColor = if (precisaConfigurar) paleta.avisoFundo else paleta.card,
                            contentColor = if (precisaConfigurar) paleta.aviso else paleta.texto,
                        ),
                        contentPadding = PaddingValues(horizontal = 18.dp, vertical = 10.dp),
                    ) {
                        Text("Guia de configuração", fontWeight = FontWeight.SemiBold)
                    }
                }
            }
        }

        if (ativa && !estado.corrompida && estado.cotas.isNotEmpty() && aoAtivarCota != null && aoPausarCota != null) {
            CartaoFoco(corFundo = paleta.card, corBorda = paleta.borda, espacamento = 8) {
                Text(
                    "Cotas de hoje",
                    style = MaterialTheme.typography.titleMedium,
                    fontWeight = FontWeight.SemiBold,
                    color = paleta.texto,
                )
                estado.cotas.forEach { item ->
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                item.nomeExibicao,
                                style = MaterialTheme.typography.bodyMedium,
                                fontWeight = FontWeight.Medium,
                                color = paleta.texto,
                            )
                            Text(
                                text = if (item.restanteSegundos > 0L) {
                                    "Restam ${formatarTempoCota(item.restanteSegundos)}"
                                } else {
                                    "Esgotada hoje"
                                },
                                style = MaterialTheme.typography.bodySmall,
                                fontFamily = FontFamily.Monospace,
                                color = if (item.emUso) paleta.ok else paleta.secundario,
                            )
                        }
                        when {
                            item.emUso -> {
                                OutlinedButton(
                                    onClick = { mensagem = aoPausarCota(item.tipo, item.alvo) },
                                    shape = CircleShape,
                                    border = BorderStroke(1.dp, paleta.bordaAviso),
                                    colors = ButtonDefaults.outlinedButtonColors(contentColor = paleta.aviso),
                                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 6.dp),
                                ) {
                                    Text("Bloquear agora", fontWeight = FontWeight.SemiBold)
                                }
                            }
                            item.restanteSegundos > 0L -> {
                                Button(
                                    onClick = { mensagem = aoAtivarCota(item.tipo, item.alvo) },
                                    shape = CircleShape,
                                    colors = ButtonDefaults.buttonColors(
                                        containerColor = paleta.destaque,
                                        contentColor = paleta.textoDestaque,
                                    ),
                                    contentPadding = PaddingValues(horizontal = 14.dp, vertical = 6.dp),
                                ) {
                                    Text("Usar cota", fontWeight = FontWeight.SemiBold)
                                }
                            }
                        }
                    }
                }
            }
        }

        if (podeIniciar) {
            CartaoFoco(corFundo = paleta.card, corBorda = paleta.borda) {
                Text(
                    "Sessão de foco",
                    style = MaterialTheme.typography.titleLarge,
                    fontWeight = FontWeight.SemiBold,
                    color = paleta.texto,
                )
                val atalhos = if (BuildConfig.EH_DEV) listOf(1, 3, 5) else listOf(25, 50, 90, 120)
                Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    atalhos.chunked(3).forEach { linha ->
                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            linha.forEach { tempo ->
                                FilterChip(
                                    selected = minutos == tempo,
                                    onClick = { duracao = tempo.toString() },
                                    label = { Text("$tempo min") },
                                    shape = CircleShape,
                                    colors = coresChip,
                                )
                            }
                        }
                    }
                }
                OutlinedTextField(
                    value = duracao,
                    onValueChange = { duracao = it.filter(Char::isDigit).take(3) },
                    label = { Text("Duração em minutos") },
                    supportingText = { Text("De $minima a $maxima minutos") },
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                    singleLine = true,
                    shape = RoundedCornerShape(14.dp),
                    modifier = Modifier.fillMaxWidth().testTag("duracao"),
                )
                Button(
                    enabled = minutos != null,
                    onClick = {
                        minutos?.let {
                            fimConfirmar = calcularMinutoFim(it)
                            minutosConfirmar = it
                        }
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
                    Text("Revisar sessão", fontWeight = FontWeight.SemiBold)
                }
                estado.inicioIndisponivelMotivo?.let { motivo ->
                    Surface(
                        shape = RoundedCornerShape(12.dp),
                        color = paleta.avisoFundo,
                        border = BorderStroke(1.dp, paleta.bordaAviso),
                        modifier = Modifier.fillMaxWidth(),
                    ) {
                        Text(
                            text = motivo,
                            color = paleta.aviso,
                            style = MaterialTheme.typography.bodySmall,
                            modifier = Modifier.padding(12.dp),
                        )
                    }
                }
            }
        }

        CartaoFoco(corFundo = paleta.card, corBorda = paleta.borda, espacamento = 8) {
            Text(
                "Permissões",
                style = MaterialTheme.typography.titleLarge,
                fontWeight = FontWeight.SemiBold,
                color = paleta.texto,
            )
            if (estado.permissoes[PermissaoPainel.ACESSIBILIDADE] == false ||
                estado.permissoes[PermissaoPainel.ADMIN] == false
            ) {
                Surface(
                    shape = RoundedCornerShape(12.dp),
                    color = paleta.avisoFundo,
                    border = BorderStroke(1.dp, paleta.bordaAviso),
                    modifier = Modifier.fillMaxWidth(),
                ) {
                    Text(
                        text = "Ordem na 1ª vez: 1. Administrador do dispositivo → 2. Configurações restritas (⋮ em Informações do app) → 3. Acessibilidade → 4. VPN.",
                        style = MaterialTheme.typography.bodySmall,
                        fontWeight = FontWeight.Medium,
                        color = paleta.aviso,
                        modifier = Modifier.padding(12.dp),
                    )
                }
            }
            estado.permissoes.forEach { (permissao, concedida) ->
                val rotulo = when (concedida) {
                    true -> "concluído"
                    false -> "pendente"
                    null -> "verificar se necessário"
                }
                val corTexto = when (concedida) {
                    true -> paleta.ok
                    false -> paleta.aviso
                    null -> paleta.secundario
                }
                val corFundo = when (concedida) {
                    true -> paleta.okFundo
                    false -> paleta.avisoFundo
                    null -> paleta.card2
                }
                val corBordaItem = when (concedida) {
                    true -> paleta.ok.copy(alpha = 0.35f)
                    false -> paleta.bordaAviso
                    null -> paleta.borda
                }
                val habilitado = (!ativa || (estado.somenteAgenda && permissao == PermissaoPainel.VPN)) &&
                    (permissao == PermissaoPainel.VPN || concedida != true)
                Surface(
                    shape = RoundedCornerShape(12.dp),
                    color = corFundo,
                    border = BorderStroke(1.dp, corBordaItem),
                    modifier = Modifier.fillMaxWidth(),
                ) {
                    TextButton(
                        onClick = {
                            if (permissao == PermissaoPainel.VPN) orientarVpn = true else aoAbrirPermissao(permissao)
                        },
                        enabled = habilitado,
                        shape = RoundedCornerShape(12.dp),
                        contentPadding = PaddingValues(horizontal = 12.dp, vertical = 10.dp),
                        colors = ButtonDefaults.textButtonColors(
                            contentColor = corTexto,
                            disabledContentColor = corTexto,
                        ),
                        modifier = Modifier.fillMaxWidth(),
                    ) {
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(10.dp),
                            verticalAlignment = Alignment.CenterVertically,
                        ) {
                            Box(
                                modifier = Modifier
                                    .size(8.dp)
                                    .background(corTexto, CircleShape),
                            )
                            Text(
                                text = "${permissao.nome}: $rotulo",
                                color = corTexto,
                                fontWeight = FontWeight.Medium,
                            )
                        }
                    }
                }
            }
            if (estado.permissoes[PermissaoPainel.ADMIN] == false) {
                Text(
                    "O administrador adiciona proteção contra desinstalação no dispositivo.",
                    style = MaterialTheme.typography.bodySmall,
                    color = paleta.secundario,
                )
            }
            if (estado.permissoes[PermissaoPainel.BATERIA] == false) {
                Text(
                    "A isenção de bateria ajuda o Android a manter o serviço em segundo plano.",
                    style = MaterialTheme.typography.bodySmall,
                    color = paleta.secundario,
                )
            }
            if (estado.permissoes.containsKey(PermissaoPainel.RESTRITAS) &&
                estado.permissoes[PermissaoPainel.RESTRITAS] == null
            ) {
                Text(
                    "Se o Android impedir a ativação da Acessibilidade, permita configurações restritas no menu de Informações do app.",
                    style = MaterialTheme.typography.bodySmall,
                    color = paleta.secundario,
                )
            }
            estado.detalhes?.let {
                Text(it, color = paleta.alerta, style = MaterialTheme.typography.bodySmall)
            }
        }

        abrirOrientacaoVpn?.let { abrir ->
            CartaoFoco(corFundo = paleta.avisoFundo, corBorda = paleta.bordaAviso, espacamento = 8) {
                Text(
                    text = "VPN sempre ativa (recomendado)",
                    style = MaterialTheme.typography.titleMedium,
                    fontWeight = FontWeight.SemiBold,
                    color = paleta.aviso,
                )
                Text(
                    text = "Configurações → Conexões → Mais configurações de conexão → VPN → engrenagem do Foco → ative apenas \"VPN sempre ativa\", mantendo \"Bloquear conexões sem VPN\" desligado.",
                    style = MaterialTheme.typography.bodySmall,
                    color = paleta.texto,
                )
                Spacer(Modifier.height(2.dp))
                OutlinedButton(
                    onClick = abrir,
                    shape = CircleShape,
                    border = BorderStroke(1.dp, paleta.bordaAviso),
                    colors = ButtonDefaults.outlinedButtonColors(
                        containerColor = paleta.card,
                        contentColor = paleta.texto,
                    ),
                ) {
                    Text("VPN sempre ativa", fontWeight = FontWeight.SemiBold)
                }
            }
        }

        CartaoFoco(corFundo = paleta.card, corBorda = paleta.borda) {
            Text(
                "Lista de bloqueio",
                style = MaterialTheme.typography.titleLarge,
                fontWeight = FontWeight.SemiBold,
                color = paleta.texto,
            )
            if (ativa) {
                Text(
                    "Durante a sessão, você pode adicionar itens à lista.",
                    style = MaterialTheme.typography.bodySmall,
                    color = paleta.secundario,
                )
            }
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                FilterChip(
                    selected = !pacote,
                    onClick = { pacote = false },
                    label = { Text("Domínio") },
                    shape = CircleShape,
                    colors = coresChip,
                )
                FilterChip(
                    selected = pacote,
                    onClick = { pacote = true },
                    label = { Text("Pacote Android") },
                    shape = CircleShape,
                    colors = coresChip,
                )
            }
            OutlinedTextField(
                value = entrada,
                onValueChange = { entrada = it },
                label = { Text("Domínio ou pacote Android") },
                singleLine = true,
                shape = RoundedCornerShape(14.dp),
                modifier = Modifier.fillMaxWidth().testTag("item"),
            )
            Button(
                enabled = entrada.isNotBlank(),
                onClick = {
                    val item = ItemLista.criar(if (pacote) TipoItem.PACOTE_ANDROID else TipoItem.DOMINIO, entrada)
                    if (item == null) {
                        mensagem = "Digite um domínio ou pacote Android válido."
                    } else {
                        mensagem = aoAdicionar(item)
                        if (mensagem == null) entrada = ""
                    }
                },
                shape = CircleShape,
                colors = ButtonDefaults.buttonColors(
                    containerColor = paleta.destaque,
                    contentColor = paleta.textoDestaque,
                    disabledContainerColor = paleta.card2,
                    disabledContentColor = paleta.fraco,
                ),
                modifier = Modifier.fillMaxWidth().height(46.dp),
            ) {
                Text("Adicionar", fontWeight = FontWeight.SemiBold)
            }
            mensagem?.let {
                Text(it, color = paleta.alerta, style = MaterialTheme.typography.bodySmall)
            }
            estado.lista.grupos.forEach { grupo ->
                Surface(
                    shape = RoundedCornerShape(14.dp),
                    color = paleta.card2,
                    border = BorderStroke(1.dp, paleta.borda),
                    modifier = Modifier.fillMaxWidth(),
                ) {
                    Column(
                        modifier = Modifier.padding(horizontal = 12.dp, vertical = 10.dp),
                        verticalArrangement = Arrangement.spacedBy(4.dp),
                    ) {
                        Row(
                            Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.SpaceBetween,
                            verticalAlignment = Alignment.CenterVertically,
                        ) {
                            Text(
                                grupo.nome.ifBlank { grupo.id },
                                Modifier.weight(1f),
                                style = MaterialTheme.typography.titleMedium,
                                fontWeight = FontWeight.Medium,
                                color = paleta.texto,
                            )
                            Switch(
                                checked = grupo.ativo,
                                onCheckedChange = { mensagem = aoAlterarGrupo(grupo.id, it) },
                                enabled = !ativa,
                                colors = SwitchDefaults.colors(
                                    checkedThumbColor = paleta.textoDestaque,
                                    checkedTrackColor = paleta.destaque,
                                    uncheckedThumbColor = paleta.secundario,
                                    uncheckedTrackColor = paleta.card,
                                    uncheckedBorderColor = paleta.borda,
                                ),
                                modifier = Modifier.semantics { contentDescription = grupo.nome.ifBlank { grupo.id } },
                            )
                        }
                        if (ClassificadorPornografia.ehGrupoPornografia(grupo)) {
                            Text(
                                "Cloudflare Família (1.1.1.3) · Bloqueio absoluto (sem cota)",
                                style = MaterialTheme.typography.bodySmall,
                                color = paleta.aviso,
                            )
                        }
                        val itens = grupo.dominios.map { ItemLista(TipoItem.DOMINIO, it) } +
                            grupo.pacotesAndroid.map { ItemLista(TipoItem.PACOTE_ANDROID, it) }
                        itens.forEach { item ->
                            TextButton(
                                onClick = { mensagem = aoRemover(grupo.id, item) },
                                enabled = !ativa,
                                contentPadding = PaddingValues(horizontal = 8.dp, vertical = 4.dp),
                                colors = ButtonDefaults.textButtonColors(
                                    contentColor = paleta.secundario,
                                    disabledContentColor = paleta.fraco,
                                ),
                            ) {
                                Text("Remover ${item.valor}")
                            }
                        }
                    }
                }
            }
        }
    }

    if (orientarVpn) {
        AlertDialog(
            onDismissRequest = { orientarVpn = false },
            containerColor = paleta.card,
            titleContentColor = paleta.texto,
            textContentColor = paleta.secundario,
            shape = RoundedCornerShape(22.dp),
            title = { Text("Configurar VPN") },
            text = { Text("Ao preparar a VPN do Foco, o Android pode substituir uma VPN que você já usa.") },
            confirmButton = {
                TextButton(
                    onClick = {
                        orientarVpn = false
                        aoAbrirPermissao(PermissaoPainel.VPN)
                    },
                    colors = ButtonDefaults.textButtonColors(contentColor = paleta.acento),
                ) { Text("Continuar para VPN", fontWeight = FontWeight.SemiBold) }
            },
            dismissButton = {
                TextButton(
                    onClick = { orientarVpn = false },
                    colors = ButtonDefaults.textButtonColors(contentColor = paleta.secundario),
                ) { Text("Cancelar") }
            },
        )
    }

    val minutoApresentado = fimConfirmar
    minutosConfirmar?.takeUnless { !podeIniciar || minutoApresentado == null }?.let { confirmar ->
        val hora = formatoHora.format(Instant.ofEpochSecond(minutoApresentado!! * 60L))
        AlertDialog(
            onDismissRequest = { minutosConfirmar = null },
            containerColor = paleta.card,
            titleContentColor = paleta.texto,
            textContentColor = paleta.secundario,
            shape = RoundedCornerShape(22.dp),
            title = { Text("Confirmar sessão") },
            text = {
                if (estado.inicioIndisponivelMotivo == AVISO_AGENDA) {
                    Text(AVISO_AGENDA)
                } else Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text("Não será possível parar até $hora. Confirmar?", color = paleta.texto)
                    val fim = Instant.ofEpochSecond(minutoApresentado * 60L).atZone(fuso)
                    val inicio = agora()
                    if (fim.toLocalDate() != inicio.atZone(fuso).toLocalDate()) {
                        Text("Término em " + fim.format(DateTimeFormatter.ofPattern("dd/MM/yyyy")))
                    }
                    if (estado.somenteAgenda || minutoApresentado > inicio.epochSecond / 60 + confirmar) {
                        Text("O término inclui os horários agendados que se unem à sessão.")
                    }
                    if (estado.horaLocal) Text("Horário estimado pelo relógio do aparelho. A duração usa o relógio interno e não muda ao acertar a hora.")
                    if (estado.permissoes[PermissaoPainel.ADMIN] == false) Text("Sem proteção adicional contra desinstalação.")
                    if (estado.permissoes[PermissaoPainel.BATERIA] == false) Text("O Android pode limitar o serviço em segundo plano.")
                    estado.inicioIndisponivelMotivo?.let { Text(it, color = paleta.aviso) }
                }
            },
            confirmButton = {
                TextButton(
                    enabled = estado.inicioDisponivel,
                    onClick = {
                        val atualizado = calcularMinutoFim(confirmar)
                        if (atualizado != minutoApresentado) {
                            fimConfirmar = atualizado
                        } else {
                            minutosConfirmar = null
                            aoConfirmar(confirmar, atualizado)
                        }
                    },
                    colors = ButtonDefaults.textButtonColors(
                        contentColor = paleta.acento,
                        disabledContentColor = paleta.fraco,
                    ),
                ) { Text("Confirmar", fontWeight = FontWeight.SemiBold) }
            },
            dismissButton = {
                TextButton(
                    onClick = { minutosConfirmar = null },
                    colors = ButtonDefaults.textButtonColors(contentColor = paleta.secundario),
                ) { Text("Cancelar") }
            },
        )
    }
}

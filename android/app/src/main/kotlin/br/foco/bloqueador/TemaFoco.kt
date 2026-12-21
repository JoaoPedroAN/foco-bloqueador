package br.foco.bloqueador

import android.app.Activity
import android.content.Context
import android.content.ContextWrapper
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.core.view.WindowCompat

internal data class PaletaFoco(
    val fundo: Color,
    val card: Color,
    val card2: Color,
    val borda: Color,
    val texto: Color,
    val secundario: Color,
    val fraco: Color,
    val destaque: Color,
    val textoDestaque: Color,
    val acento: Color,
    val ok: Color,
    val okFundo: Color,
    val aviso: Color,
    val avisoFundo: Color,
    val bordaAviso: Color,
    val alerta: Color,
    val alertaFundo: Color,
    val info: Color,
    val roxo: Color,
)

internal val PaletaEscuroB = PaletaFoco(
    fundo = Color(0xFF15171A),
    card = Color(0xFF202327),
    card2 = Color(0xFF292D32),
    borda = Color(0xFF383C40),
    texto = Color(0xFFE9EAEE),
    secundario = Color(0xFFACB3BF),
    fraco = Color(0xFF717684),
    destaque = Color(0xFFD4EE5E),
    textoDestaque = Color(0xFF1C1E24),
    acento = Color(0xFFD4EE5E),
    ok = Color(0xFF5BCF9C),
    okFundo = Color(0xFF1A332A),
    aviso = Color(0xFFF59A5E),
    avisoFundo = Color(0xFF33261C),
    bordaAviso = Color(0xFF66472E),
    alerta = Color(0xFFEE6672),
    alertaFundo = Color(0xFF381E22),
    info = Color(0xFF62C9EC),
    roxo = Color(0xFFAE9BF5),
)

internal val PaletaClaroD = PaletaFoco(
    fundo = Color(0xFFF3F4EF),
    card = Color(0xFFFFFFFF),
    card2 = Color(0xFFF2F4EE),
    borda = Color(0xFFDFE3D9),
    texto = Color(0xFF25262C),
    secundario = Color(0xFF59645D),
    fraco = Color(0xFF8E9590),
    destaque = Color(0xFF25262C),
    textoDestaque = Color(0xFFFBFAF8),
    acento = Color(0xFFA9C93A),
    ok = Color(0xFF2FA572),
    okFundo = Color(0xFFE5F5EE),
    aviso = Color(0xFFB85A1B),
    avisoFundo = Color(0xFFFCEEE2),
    bordaAviso = Color(0xFFEBC4A3),
    alerta = Color(0xFFDD5160),
    alertaFundo = Color(0xFFFDECEE),
    info = Color(0xFF2EA6CF),
    roxo = Color(0xFF7F68E0),
)

internal val LocalPaletaFoco = staticCompositionLocalOf { PaletaEscuroB }

internal object PreferenciaTema {
    private const val ARQUIVO = "foco_tema"
    private const val CHAVE_ESCURO = "escuro"

    fun carregar(context: Context): Boolean =
        context.applicationContext
            .getSharedPreferences(ARQUIVO, Context.MODE_PRIVATE)
            .getBoolean(CHAVE_ESCURO, true)

    fun salvar(context: Context, escuro: Boolean) {
        context.applicationContext
            .getSharedPreferences(ARQUIVO, Context.MODE_PRIVATE)
            .edit()
            .putBoolean(CHAVE_ESCURO, escuro)
            .apply()
    }
}

private tailrec fun Context.encontrarActivity(): Activity? = when (this) {
    is Activity -> this
    is ContextWrapper -> baseContext.encontrarActivity()
    else -> null
}

@Composable
internal fun TemaFoco(
    escuro: Boolean,
    content: @Composable () -> Unit,
) {
    val paleta = if (escuro) PaletaEscuroB else PaletaClaroD
    val esquema = if (escuro) {
        darkColorScheme(
            primary = paleta.destaque,
            onPrimary = paleta.textoDestaque,
            secondary = paleta.acento,
            onSecondary = paleta.textoDestaque,
            secondaryContainer = paleta.card2,
            onSecondaryContainer = paleta.texto,
            background = paleta.fundo,
            onBackground = paleta.texto,
            surface = paleta.card,
            onSurface = paleta.texto,
            surfaceVariant = paleta.card2,
            onSurfaceVariant = paleta.secundario,
            outline = paleta.borda,
            outlineVariant = paleta.borda,
            error = paleta.alerta,
            onError = Color.White,
            errorContainer = paleta.alertaFundo,
            onErrorContainer = paleta.alerta,
        )
    } else {
        lightColorScheme(
            primary = paleta.destaque,
            onPrimary = paleta.textoDestaque,
            secondary = paleta.acento,
            onSecondary = paleta.texto,
            secondaryContainer = paleta.card2,
            onSecondaryContainer = paleta.texto,
            background = paleta.fundo,
            onBackground = paleta.texto,
            surface = paleta.card,
            onSurface = paleta.texto,
            surfaceVariant = paleta.card2,
            onSurfaceVariant = paleta.secundario,
            outline = paleta.borda,
            outlineVariant = paleta.borda,
            error = paleta.alerta,
            onError = Color.White,
            errorContainer = paleta.alertaFundo,
            onErrorContainer = paleta.alerta,
        )
    }
    val view = LocalView.current
    if (!view.isInEditMode) {
        SideEffect {
            val window = view.context.encontrarActivity()?.window ?: return@SideEffect
            val controller = WindowCompat.getInsetsController(window, view)
            controller.isAppearanceLightStatusBars = !escuro
            controller.isAppearanceLightNavigationBars = !escuro
        }
    }
    CompositionLocalProvider(LocalPaletaFoco provides paleta) {
        MaterialTheme(
            colorScheme = esquema,
            content = content,
        )
    }
}

/**
 * Logo geométrico D: fundo grafite arredondado com arco de cadeado, escudo verde-lima
 * e monograma F recortado — espelha o adaptive icon em res/drawable/ic_launcher_foreground.xml.
 */
@Composable
internal fun LogoFocoD(modifier: Modifier = Modifier) {
    val corFundo = Color(0xFF15171A)
    val corBorda = Color(0xFF383C40)
    val corLima = Color(0xFFD4EE5E)
    Canvas(modifier = modifier) {
        val sx = size.width / 108f
        val sy = size.height / 108f
        val s = minOf(sx, sy)
        val raio = CornerRadius(24f * s, 24f * s)
        drawRoundRect(color = corFundo, cornerRadius = raio)
        drawRoundRect(
            color = corBorda,
            cornerRadius = raio,
            style = Stroke(width = 2.5f * s),
        )

        // Arco do cadeado (mesmas coordenadas de ic_launcher_foreground.xml).
        val archPath = Path().apply {
            moveTo(43f * s, 41f * s)
            lineTo(43f * s, 36f * s)
            cubicTo(43f * s, 29.9f * s, 47.9f * s, 25f * s, 54f * s, 25f * s)
            cubicTo(60.1f * s, 25f * s, 65f * s, 29.9f * s, 65f * s, 36f * s)
            lineTo(65f * s, 41f * s)
        }
        drawPath(
            path = archPath,
            color = corLima,
            style = Stroke(width = 5f * s, cap = StrokeCap.Round),
        )

        // Escudo.
        val shieldPath = Path().apply {
            moveTo(34f * s, 39f * s)
            lineTo(74f * s, 39f * s)
            cubicTo(76.67f * s, 39f * s, 78f * s, 40.33f * s, 78f * s, 43f * s)
            lineTo(78f * s, 56f * s)
            cubicTo(78f * s, 70f * s, 67f * s, 79f * s, 54f * s, 84f * s)
            cubicTo(41f * s, 79f * s, 30f * s, 70f * s, 30f * s, 56f * s)
            lineTo(30f * s, 43f * s)
            cubicTo(30f * s, 40.33f * s, 31.33f * s, 39f * s, 34f * s, 39f * s)
            close()
        }
        drawPath(path = shieldPath, color = corLima)

        // Monograma F recortado em grafite.
        val fPath = Path().apply {
            moveTo(45f * s, 48f * s)
            lineTo(65f * s, 48f * s)
            lineTo(65f * s, 54f * s)
            lineTo(51f * s, 54f * s)
            lineTo(51f * s, 58f * s)
            lineTo(61f * s, 58f * s)
            lineTo(61f * s, 63.5f * s)
            lineTo(51f * s, 63.5f * s)
            lineTo(51f * s, 73f * s)
            lineTo(45f * s, 73f * s)
            close()
        }
        drawPath(path = fPath, color = corFundo)
    }
}

@Composable
internal fun CabecalhoFoco(
    titulo: String,
    escuro: Boolean,
    aoAlternarTema: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val paleta = LocalPaletaFoco.current
    Row(
        modifier = modifier.fillMaxWidth(),
        horizontalArrangement = Arrangement.spacedBy(12.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Row(
            modifier = Modifier.weight(1f),
            horizontalArrangement = Arrangement.spacedBy(12.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            LogoFocoD(modifier = Modifier.size(36.dp))
            Text(
                text = titulo,
                style = if (titulo.length > 14) MaterialTheme.typography.titleLarge else MaterialTheme.typography.headlineMedium,
                fontWeight = FontWeight.Bold,
                color = paleta.texto,
                maxLines = 2,
                overflow = TextOverflow.Ellipsis,
            )
        }
        OutlinedButton(
            onClick = aoAlternarTema,
            shape = CircleShape,
            border = BorderStroke(1.dp, paleta.borda),
            colors = ButtonDefaults.outlinedButtonColors(
                containerColor = paleta.card,
                contentColor = paleta.texto,
            ),
            contentPadding = PaddingValues(horizontal = 14.dp, vertical = 8.dp),
        ) {
            Text(
                text = if (escuro) "Claro" else "Escuro",
                style = MaterialTheme.typography.labelLarge,
                fontWeight = FontWeight.SemiBold,
                maxLines = 1,
                softWrap = false,
            )
        }
    }
}

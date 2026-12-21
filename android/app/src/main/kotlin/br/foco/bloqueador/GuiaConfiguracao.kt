package br.foco.bloqueador

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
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
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp

@Composable
internal fun TelaGuiaConfiguracao(
    estado: EstadoPainel,
    escuro: Boolean,
    aoAlternarTema: () -> Unit,
    aoAbrirPermissao: (PermissaoPainel) -> Unit,
    aoAbrirVpnSistema: () -> Unit,
    aoVoltar: () -> Unit,
) {
    val paleta = LocalPaletaFoco.current
    val acessibilidadeOk = estado.permissoes[PermissaoPainel.ACESSIBILIDADE] == true
    val vpnOk = estado.permissoes[PermissaoPainel.VPN] == true
    val adminOk = estado.permissoes[PermissaoPainel.ADMIN] == true
    val bateriaOk = estado.permissoes[PermissaoPainel.BATERIA] == true
    val alarmesOk = estado.permissoes[PermissaoPainel.ALARMES] != false

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(paleta.fundo)
            .safeDrawingPadding()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 20.dp, vertical = 20.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        CabecalhoFoco(
            titulo = "Guia de configuração",
            escuro = escuro,
            aoAlternarTema = aoAlternarTema,
        )

        OutlinedButton(
            onClick = aoVoltar,
            shape = CircleShape,
            border = BorderStroke(1.dp, paleta.borda),
            colors = ButtonDefaults.outlinedButtonColors(
                containerColor = paleta.card,
                contentColor = paleta.texto,
            ),
            contentPadding = PaddingValues(horizontal = 18.dp, vertical = 10.dp),
        ) {
            Text("Voltar ao início", fontWeight = FontWeight.SemiBold)
        }

        Surface(
            shape = RoundedCornerShape(18.dp),
            color = paleta.card2,
            border = BorderStroke(1.dp, paleta.borda),
            modifier = Modifier.fillMaxWidth(),
        ) {
            Text(
                text = "Você só precisa fazer estes passos uma única vez. Depois disso, basta escolher os minutos e iniciar a sessão.",
                style = MaterialTheme.typography.bodyMedium,
                color = paleta.secundario,
                modifier = Modifier.padding(16.dp),
            )
        }

        CartaoPassoGuia(
            numero = "1",
            titulo = "Ativar Administrador do dispositivo (faça primeiro)",
            concluido = adminOk,
            descricao = "No Android/Samsung, ative o Administrador do dispositivo antes de mexer nas configurações restritas. " +
                "Além de preparar a liberação da etapa seguinte, ele impede desinstalar o Foco enquanto houver sessão ou horário ativo.",
            rotuloBotao = if (adminOk) null else "Ativar Administrador do dispositivo",
            aoClicar = { aoAbrirPermissao(PermissaoPainel.ADMIN) },
        )

        CartaoPassoGuia(
            numero = "2",
            titulo = "Liberar configurações restritas",
            concluido = acessibilidadeOk,
            descricao = "Depois do Passo 1: no Android 13+ e Samsung One UI, apps instalados fora da Play Store vêm com a Acessibilidade bloqueada. " +
                "Toque no botão abaixo para abrir Informações do app (não entre em \"Permissões do app\"), toque nos 3 pontinhos (⋮) " +
                "no canto superior direito e escolha \"Permitir configurações restritas\".",
            rotuloBotao = if (acessibilidadeOk) null else "Abrir Informações do app",
            aoClicar = { aoAbrirPermissao(PermissaoPainel.RESTRITAS) },
        )

        CartaoPassoGuia(
            numero = "3",
            titulo = "Ativar Acessibilidade do Foco",
            concluido = acessibilidadeOk,
            descricao = "Abra Acessibilidade → Aplicativos instalados → Foco e ative a chave. " +
                "É essa permissão que bloqueia apps (redes sociais, Play Store, Galaxy Store), filtra sites nos navegadores e impede burlar o bloqueio nas Configurações.",
            rotuloBotao = if (acessibilidadeOk) null else "Abrir Acessibilidade",
            aoClicar = { aoAbrirPermissao(PermissaoPainel.ACESSIBILIDADE) },
        )

        CartaoPassoGuia(
            numero = "4",
            titulo = "Autorizar a VPN local (apenas 1 vez)",
            concluido = vpnOk,
            descricao = "Toque no botão abaixo e aceite a \"Solicitação de conexão\" do Android. " +
                "A VPN roda 100% local no aparelho só para filtrar DNS — depois dessa primeira vez, o Foco reconhece automaticamente.",
            rotuloBotao = if (vpnOk) null else "Autorizar VPN agora",
            aoClicar = { aoAbrirPermissao(PermissaoPainel.VPN) },
        )

        CartaoPassoGuia(
            numero = "5",
            titulo = "Ligar \"VPN sempre ativa\" (depois do Passo 4)",
            concluido = false,
            opcional = true,
            descricao = "Só depois de concluir o Passo 4 o Foco aparece na lista de VPN do celular (não toque no \"+\" de \"Editar rede VPN\").\n\n" +
                "1. Abra Configurações → Conexões → Mais configurações de conexão → VPN.\n" +
                "2. Toque na engrenagem ao lado de Foco.\n" +
                "3. Ligue apenas \"VPN sempre ativa\".\n" +
                "4. Mantenha \"Bloquear conexões sem VPN\" DESLIGADO para sua internet voltar ao normal ao fim da sessão.",
            rotuloBotao = if (vpnOk) "Abrir configurações de VPN" else "Conclua o Passo 4 primeiro",
            botaoHabilitado = vpnOk,
            aoClicar = aoAbrirVpnSistema,
        )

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
                Row(
                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    BadgePasso("6", concluido = bateriaOk && alarmesOk)
                    Text(
                        text = "Proteções extras recomendadas",
                        style = MaterialTheme.typography.titleMedium,
                        fontWeight = FontWeight.SemiBold,
                        color = paleta.texto,
                    )
                }
                Text(
                    text = "Evitam que o celular pause o Foco em segundo plano ou atrase horários agendados.",
                    style = MaterialTheme.typography.bodySmall,
                    color = paleta.secundario,
                )
                LinhaExtraGuia(
                    titulo = "Isenção de bateria",
                    detalhe = "Evita o sistema pausar o bloqueio em segundo plano.",
                    concluido = bateriaOk,
                    aoClicar = { aoAbrirPermissao(PermissaoPainel.BATERIA) },
                )
                if (estado.permissoes.containsKey(PermissaoPainel.ALARMES)) {
                    LinhaExtraGuia(
                        titulo = "Alarmes exatos",
                        detalhe = "Garante início e liberação pontual nos horários.",
                        concluido = alarmesOk,
                        aoClicar = { aoAbrirPermissao(PermissaoPainel.ALARMES) },
                    )
                }
            }
        }
    }
}

@Composable
private fun BadgePasso(numero: String, concluido: Boolean) {
    val paleta = LocalPaletaFoco.current
    Box(
        modifier = Modifier
            .size(28.dp)
            .background(if (concluido) paleta.okFundo else paleta.destaque, CircleShape),
        contentAlignment = Alignment.Center,
    ) {
        Text(
            text = if (concluido) "✓" else numero,
            color = if (concluido) paleta.ok else paleta.textoDestaque,
            fontWeight = FontWeight.Bold,
            style = MaterialTheme.typography.labelLarge,
        )
    }
}

@Composable
private fun CartaoPassoGuia(
    numero: String,
    titulo: String,
    concluido: Boolean,
    descricao: String,
    rotuloBotao: String?,
    aoClicar: () -> Unit,
    opcional: Boolean = false,
    botaoHabilitado: Boolean = true,
) {
    val paleta = LocalPaletaFoco.current
    Surface(
        shape = RoundedCornerShape(18.dp),
        color = paleta.card,
        border = BorderStroke(1.dp, if (concluido) paleta.ok.copy(alpha = 0.4f) else paleta.borda),
        modifier = Modifier.fillMaxWidth(),
    ) {
        Column(
            modifier = Modifier.padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(10.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                BadgePasso(numero, concluido = concluido)
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = titulo,
                        style = MaterialTheme.typography.titleMedium,
                        fontWeight = FontWeight.SemiBold,
                        color = paleta.texto,
                    )
                    if (concluido) {
                        Text(
                            text = "Concluído",
                            style = MaterialTheme.typography.labelMedium,
                            color = paleta.ok,
                            fontWeight = FontWeight.SemiBold,
                        )
                    } else if (!opcional) {
                        Text(
                            text = "Pendente",
                            style = MaterialTheme.typography.labelMedium,
                            color = paleta.aviso,
                            fontWeight = FontWeight.SemiBold,
                        )
                    }
                }
            }
            Text(
                text = descricao,
                style = MaterialTheme.typography.bodySmall,
                color = paleta.secundario,
            )
            if (rotuloBotao != null) {
                Button(
                    onClick = aoClicar,
                    enabled = botaoHabilitado,
                    shape = CircleShape,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = paleta.destaque,
                        contentColor = paleta.textoDestaque,
                        disabledContainerColor = paleta.card2,
                        disabledContentColor = paleta.fraco,
                    ),
                    modifier = Modifier.fillMaxWidth(),
                ) {
                    Text(rotuloBotao, fontWeight = FontWeight.SemiBold)
                }
            }
        }
    }
}

@Composable
private fun LinhaExtraGuia(
    titulo: String,
    detalhe: String,
    concluido: Boolean,
    aoClicar: () -> Unit,
) {
    val paleta = LocalPaletaFoco.current
    Surface(
        shape = RoundedCornerShape(12.dp),
        color = if (concluido) paleta.okFundo else paleta.card2,
        border = BorderStroke(1.dp, if (concluido) paleta.ok.copy(alpha = 0.35f) else paleta.borda),
        modifier = Modifier.fillMaxWidth(),
    ) {
        Row(
            modifier = Modifier.padding(horizontal = 12.dp, vertical = 10.dp),
            horizontalArrangement = Arrangement.spacedBy(10.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Column(modifier = Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                Text(
                    text = titulo,
                    style = MaterialTheme.typography.bodyMedium,
                    fontWeight = FontWeight.Medium,
                    color = if (concluido) paleta.ok else paleta.texto,
                )
                Text(
                    text = detalhe,
                    style = MaterialTheme.typography.bodySmall,
                    color = paleta.secundario,
                )
            }
            if (concluido) {
                Text(
                    text = "Ativo",
                    style = MaterialTheme.typography.labelMedium,
                    fontWeight = FontWeight.SemiBold,
                    color = paleta.ok,
                )
            } else {
                OutlinedButton(
                    onClick = aoClicar,
                    shape = CircleShape,
                    border = BorderStroke(1.dp, paleta.borda),
                    contentPadding = PaddingValues(horizontal = 14.dp, vertical = 6.dp),
                ) {
                    Text("Ativar", color = paleta.texto, fontWeight = FontWeight.SemiBold)
                }
            }
        }
    }
}

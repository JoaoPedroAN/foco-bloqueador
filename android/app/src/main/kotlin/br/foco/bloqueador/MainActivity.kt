package br.foco.bloqueador

import android.accessibilityservice.AccessibilityServiceInfo
import android.content.ActivityNotFoundException
import android.content.Intent
import android.net.Uri
import android.net.VpnService
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.ResultReceiver
import android.provider.Settings
import android.view.accessibility.AccessibilityManager
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.material3.Surface
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import br.foco.bloqueador.nucleo.ItemLista
import br.foco.bloqueador.nucleo.ListaBloqueio
import br.foco.bloqueador.nucleo.ListaPadrao
import br.foco.bloqueador.nucleo.RepositorioLista
import br.foco.bloqueador.nucleo.TipoItem
import java.io.File
import java.time.ZoneId
import kotlinx.coroutines.delay

class MainActivity : ComponentActivity() {
    private var minutosPendentesDev = 0
    private var vpnConferida: Boolean? = null
    private var painel by mutableStateOf(EstadoPainel())
    private var temaEscuro by mutableStateOf(true)
    private val controle by lazy { ControleGlobal.obter(this) }
    private var erroPermissao: String? = null

    private val consentimentoVpn = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) {
        vpnConferida = it.resultCode == RESULT_OK
        if (vpnConferida == false) erroPermissao = "A VPN do Foco ainda aguarda autorização."
        atualizarPainel()
    }

    private val consentimentoDev = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) {
        val minutos = minutosPendentesDev
        minutosPendentesDev = 0
        if (it.resultCode == RESULT_OK && minutos > 0) FocoVpnService.iniciar(this, minutos)
        atualizarPainel()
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
        minutosPendentesDev = minutos
        if (FocoVpnService.usaDnsParticularEstrito(this)) {
            FocoVpnService.iniciar(this, minutos)
            abrirOrientacao()
            return
        }
        val precisa = VpnService.prepare(this)
        if (precisa == null) FocoVpnService.iniciar(this, minutos) else consentimentoDev.launch(precisa)
    }

    override fun onResume() {
        super.onResume()
        temaEscuro = PreferenciaTema.carregar(this)
        atualizarPainel()
    }

    private fun alternarTema() {
        val novo = !temaEscuro
        temaEscuro = novo
        PreferenciaTema.salvar(this, novo)
    }

    private fun atualizarPainel() {
        val acessibilidade = getSystemService(AccessibilityManager::class.java)
            .getEnabledAccessibilityServiceList(AccessibilityServiceInfo.FEEDBACK_ALL_MASK)
            .any { it.resolveInfo.serviceInfo.packageName == packageName }
        val vpnAutorizada = runCatching { VpnService.prepare(this) == null }.getOrDefault(false)
        vpnConferida = vpnAutorizada
        val permissoes = linkedMapOf<PermissaoPainel, Boolean?>(
            PermissaoPainel.VPN to vpnAutorizada,
            PermissaoPainel.ACESSIBILIDADE to acessibilidade,
            PermissaoPainel.ADMIN to FocoAdminReceiver.ativo(this),
            PermissaoPainel.BATERIA to IsencaoDeBateria.concedida(this),
        )
        if (Build.VERSION.SDK_INT >= 31) {
            permissoes[PermissaoPainel.ALARMES] = AgendaAndroid.permitido(this)
        }
        if (Build.VERSION.SDK_INT >= 33) {
            // Acessibilidade ativa não comprova a autorização de configurações restritas.
            permissoes[PermissaoPainel.RESTRITAS] = null
        }
        val impedimento = impedimentoInicio(acessibilidade)
        painel = EstadoPainel(
            permissoes = permissoes,
            lista = controle.lista(),
            segundosRestantes = controle.tempoRestante()?.seconds,
            inicioDisponivel = impedimento == null,
            inicioIndisponivelMotivo = impedimento,
            detalhes = erroPermissao,
            horaLocal = controle.usaHoraLocal(),
            somenteAgenda = controle.janelaAtiva && !controle.manualAtiva,
            cotas = controle.cotasResumo(),
            corrompida = controle.corrompida,
        )
    }

    private fun impedimentoInicio(acessibilidade: Boolean): String? {
        if (controle.agendaDisponivel() == null) return AVISO_AGENDA
        return impedimentoInicioPainel(
            dev = BuildConfig.EH_DEV,
            dnsEstrito = FocoVpnService.usaDnsParticularEstrito(this),
            acessibilidade = acessibilidade,
            vpnConferida = vpnConferida == true,
        )
    }

    private fun conferirPermissao(permissao: PermissaoPainel) {
        erroPermissao = null
        val pedido = when (permissao) {
            PermissaoPainel.VPN -> VpnService.prepare(this).also { vpnConferida = it == null }
            PermissaoPainel.ACESSIBILIDADE -> Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS)
            PermissaoPainel.ADMIN -> FocoAdminReceiver.pedido(this)
            PermissaoPainel.BATERIA -> IsencaoDeBateria.pedido(this)
            PermissaoPainel.ALARMES -> Intent(Settings.ACTION_REQUEST_SCHEDULE_EXACT_ALARM, Uri.parse("package:$packageName"))
            PermissaoPainel.RESTRITAS -> {
                erroPermissao = "Em Informações do app, toque no menu de três pontos e em Permitir configurações restritas, se o Android oferecer a opção."
                Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", packageName, null))
            }
        }
        try {
            if (permissao == PermissaoPainel.VPN && pedido != null) {
                consentimentoVpn.launch(pedido)
            } else if (pedido != null) {
                startActivity(pedido)
            }
        } catch (_: ActivityNotFoundException) {
            erroPermissao = "Esta opção precisa ser aberta diretamente nas Configurações do Android."
        }
        atualizarPainel()
    }

    private fun confirmarSessao(minutos: Int, minutoConfirmado: Long) {
        atualizarPainel()
        if (!painel.inicioDisponivel || controle.manualAtiva) return
        if (VpnService.prepare(this) != null) {
            vpnConferida = false
            erroPermissao = "A autorização mudou. Confira a VPN antes de confirmar uma nova sessão."
            atualizarPainel()
            return
        }
        FocoVpnService.iniciar(this, minutos, minutoConfirmado, object : ResultReceiver(Handler(Looper.getMainLooper())) {
            override fun onReceiveResult(resultCode: Int, resultData: Bundle?) {
                if (isDestroyed) return
                val motivo = resultData?.getString(FocoVpnService.MOTIVO_INICIO)
                erroPermissao = when (motivo) {
                    null -> null
                    "fim_confirmado_mudou" -> "O horário de término mudou. Confira o novo horário."
                    "agenda_indisponivel" -> AVISO_AGENDA
                    "ja_ativa" -> "Já existe uma sessão em andamento."
                    "dns_particular_estrito" -> "Ajuste o DNS particular para iniciar uma sessão."
                    else -> "O Foco não conseguiu iniciar a sessão."
                }
                atualizarPainel()
                if (motivo == "fim_confirmado_mudou") painel = painel.copy(minutosParaRevisar = minutos)
            }
        })
    }

    override fun onSaveInstanceState(outState: Bundle) {
        super.onSaveInstanceState(outState)
        outState.putInt("minutos_pendentes_dev", minutosPendentesDev)
    }

    private fun abrirOrientacao() {
        startActivity(Intent(this, OrientacaoVpnActivity::class.java))
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        temaEscuro = PreferenciaTema.carregar(this)
        if (savedInstanceState == null) {
            tratarPedidoDeDesenvolvimento(intent)
        } else {
            minutosPendentesDev = savedInstanceState.getInt("minutos_pendentes_dev")
        }
        if (BuildConfig.EH_DEV && intent?.getBooleanExtra("orientar_vpn", false) == true) abrirOrientacao()
        setContent {
            TemaFoco(escuro = temaEscuro) {
                Surface(modifier = Modifier.fillMaxSize(), color = LocalPaletaFoco.current.fundo) {
                    LaunchedEffect(Unit) {
                        while (true) {
                            delay(1_000)
                            val restante = controle.tempoRestante()?.seconds
                            val impedimento = impedimentoInicio(painel.permissoes[PermissaoPainel.ACESSIBILIDADE] == true)
                            val horaLocal = controle.usaHoraLocal()
                            val cotasAtuais = controle.cotasResumo()
                            val corrompidaAtual = controle.corrompida
                            if (painel.segundosRestantes != restante || painel.inicioIndisponivelMotivo != impedimento ||
                                painel.horaLocal != horaLocal || painel.cotas != cotasAtuais ||
                                painel.corrompida != corrompidaAtual
                            ) {
                                painel = painel.copy(
                                    segundosRestantes = restante,
                                    inicioDisponivel = impedimento == null,
                                    inicioIndisponivelMotivo = impedimento,
                                    horaLocal = horaLocal,
                                    somenteAgenda = controle.janelaAtiva && !controle.manualAtiva,
                                    cotas = cotasAtuais,
                                    corrompida = corrompidaAtual,
                                )
                            }
                        }
                    }
                    var horarios by remember { mutableStateOf(false) }
                    var cotasTela by remember { mutableStateOf(false) }
                    var guia by remember { mutableStateOf(false) }
                    BackHandler(enabled = horarios || cotasTela || guia) {
                        horarios = false
                        cotasTela = false
                        guia = false
                        atualizarPainel()
                    }
                    when {
                        horarios -> TelaHorarios(
                            controle = controle,
                            painel = painel,
                            escuro = temaEscuro,
                            aoAlternarTema = ::alternarTema,
                        ) {
                            horarios = false
                            atualizarPainel()
                        }
                        cotasTela -> TelaCotas(
                            controle = controle,
                            escuro = temaEscuro,
                            aoAlternarTema = ::alternarTema,
                        ) {
                            cotasTela = false
                            atualizarPainel()
                        }
                        guia -> TelaGuiaConfiguracao(
                            estado = painel,
                            escuro = temaEscuro,
                            aoAlternarTema = ::alternarTema,
                            aoAbrirPermissao = ::conferirPermissao,
                            aoAbrirVpnSistema = {
                                runCatching { startActivity(Intent(Settings.ACTION_VPN_SETTINGS)) }
                            },
                            aoVoltar = {
                                guia = false
                                atualizarPainel()
                            },
                        )
                        else -> PainelFoco(
                            abrirHorarios = { horarios = true },
                            abrirCotas = { cotasTela = true },
                            abrirGuia = { guia = true },
                            aoAtivarCota = { tipo, alvo ->
                                controle.ativarCota(tipo, alvo).also { atualizarPainel() }
                            },
                            aoPausarCota = { tipo, alvo ->
                                controle.pausarCota(tipo, alvo).also { atualizarPainel() }
                            },
                            estado = painel,
                            agora = controle::horaParaConfirmar,
                            preverFim = controle::preverFim,
                            fuso = ZoneId.systemDefault(),
                            aoAbrirPermissao = ::conferirPermissao,
                            aoConfirmar = ::confirmarSessao,
                            aoAdicionar = { item -> controle.adicionarItem(item).also { atualizarPainel() } },
                            aoAlterarGrupo = { id, ativa ->
                                controle.editarLista { it.comGrupoAtivo(id, ativa) }.also { atualizarPainel() }
                            },
                            aoRemover = { id, item ->
                                controle.editarLista { atual ->
                                    ListaBloqueio(atual.versao, atual.grupos.map { grupo ->
                                        if (grupo.id != id) grupo
                                        else if (item.tipo == TipoItem.DOMINIO) grupo.copy(dominios = grupo.dominios - item.valor)
                                        else grupo.copy(pacotesAndroid = grupo.pacotesAndroid - item.valor)
                                    })
                                }.also { atualizarPainel() }
                            },
                            abrirOrientacaoVpn = ::abrirOrientacao,
                            aoExibirRevisao = { painel = painel.copy(minutosParaRevisar = null) },
                            escuro = temaEscuro,
                            aoAlternarTema = ::alternarTema,
                        )
                    }
                }
            }
        }
    }
}

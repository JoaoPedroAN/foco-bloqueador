#!/usr/bin/env bash
set -euo pipefail
[[ "${GITHUB_ACTIONS:-}" == true ]]
saida="$1"
pacote=br.foco.bloqueador.dev
componente="$pacote/br.foco.bloqueador"
admin="$componente.FocoAdminReceiver"
acessibilidade="$componente.FocoAcessibilidade"
exec > >(tee "$saida/a05-provas.log") 2>&1

global() { adb shell settings get global "$1" | tr -d '\r'; }
restaurar_global() {
  if [[ "$2" == null ]]; then adb shell settings delete global "$1" >/dev/null
  else adb shell settings put global "$1" "$2"; fi
}
modo=$(global private_dns_mode)
provedor=$(global private_dns_specifier)
cleanup() {
  local resultado=$?
  if (( resultado )); then
    adb exec-out screencap -p > "$saida/a05-falha.png" || true
    ui_dump > "$saida/a05-falha-ui.xml" || true
    adb logcat -d -s FocoBoot:I FocoVpn:V FocoSessao:I A05Prova:I > "$saida/a05-logcat-falha.txt" || true
    adb shell dumpsys activity activities > "$saida/a05-atividades-falha.txt" || true
  fi
  restaurar_global private_dns_mode "$modo" || true
  restaurar_global private_dns_specifier "$provedor" || true
  exit "$resultado"
}
trap cleanup EXIT

aguardar() {
  local segundos=$1; shift
  local limite=$((SECONDS + segundos))
  until "$@"; do
    if (( SECONDS >= limite )); then echo "Tempo excedido: $*" >&2; return 1; fi
    sleep 1
  done
}
capturar() {
  adb exec-out screencap -p > "$saida/$1.png"
  test -s "$saida/$1.png"
}
atividade() {
  adb shell dumpsys activity activities | awk -v alvo="$1" '
    /topResumedActivity|mResumedActivity/ && index($0, alvo) { achou=1 }
    END { exit !achou }'
}
vpn() {
  adb shell dumpsys activity services "$pacote" | grep -F 'isForeground=true' >/dev/null &&
    adb shell ip -4 addr show | grep -F '10.77.0.2/' >/dev/null
}
sem_vpn() {
  ! adb shell dumpsys activity services "$pacote" | grep -F 'isForeground=true' >/dev/null &&
    ! adb shell ip -4 addr show | grep -F '10.77.0.2/' >/dev/null
}
admin_ativo() { adb shell dumpsys device_policy | grep -E "${pacote}/.*FocoAdminReceiver" >/dev/null; }
boot_concluido() { [[ "$(adb shell getprop sys.boot_completed | tr -d '\r')" == 1 ]]; }

ui_dump() {
  adb shell uiautomator dump /data/local/tmp/a05-ui.xml >/dev/null 2>&1 || return 1
  adb exec-out cat /data/local/tmp/a05-ui.xml
}

texto_visivel() {
  local padrao="$1"
  local xml
  xml=$(ui_dump) || return 1
  [[ -n "$xml" ]] || return 1
  python3 -c '
import re, sys, xml.etree.ElementTree as ET
padrao = re.compile(sys.argv[1], re.I)
root = ET.fromstring(sys.stdin.read())
for n in root.iter("node"):
    for k in ("text", "content-desc"):
        v = n.attrib.get(k, "")
        if v and padrao.search(v):
            sys.exit(0)
sys.exit(1)
' "$padrao" <<<"$xml"
}

coordenadas_texto() {
  local padrao="$1"
  local xml
  xml=$(ui_dump) || return 1
  [[ -n "$xml" ]] || return 1
  python3 -c '
import re, sys, xml.etree.ElementTree as ET
padrao = re.compile(sys.argv[1], re.I)
m_bounds = re.compile(r"\[(\d+),(\d+)\]\[(\d+),(\d+)\]")
root = ET.fromstring(sys.stdin.read())
for n in root.iter("node"):
    for k in ("text", "content-desc"):
        v = n.attrib.get(k, "")
        if v and padrao.search(v):
            m = m_bounds.match(n.attrib.get("bounds", ""))
            if m:
                x1, y1, x2, y2 = map(int, m.groups())
                print((x1 + x2) // 2, (y1 + y2) // 2)
                sys.exit(0)
sys.exit(1)
' "$padrao" <<<"$xml"
}

tocar_texto() {
  local padrao="$1"
  local coords=""
  local limite=$((SECONDS + 10))
  until coords=$(coordenadas_texto "$padrao"); do
    if (( SECONDS >= limite )); then echo "Elemento não encontrado: $padrao" >&2; return 1; fi
    sleep 1
  done
  local x y
  read -r x y <<<"$coords"
  adb shell input tap "$x" "$y"
}

scroll_e_tocar_texto() {
  local padrao="$1"
  local i coords=""
  for i in 1 2 3 4; do
    if coords=$(coordenadas_texto "$padrao"); then
      local x y
      read -r x y <<<"$coords"
      adb shell input tap "$x" "$y"
      return 0
    fi
    adb shell input swipe 360 950 360 350 >/dev/null 2>&1 || true
    sleep 1
  done
  echo "Elemento não encontrado após scroll: $padrao" >&2
  return 1
}

tocar_engrenagem_vpn() {
  local xml coords=""
  local limite=$((SECONDS + 15))
  until
    xml=$(ui_dump) && [[ -n "$xml" ]] &&
    coords=$(python3 -c '
import re, sys, xml.etree.ElementTree as ET
m_bounds = re.compile(r"\[(\d+),(\d+)\]\[(\d+),(\d+)\]")
root = ET.fromstring(sys.stdin.read())
alvo_y = None
for n in root.iter("node"):
    if n.attrib.get("text") == "Foco Dev":
        m = m_bounds.match(n.attrib.get("bounds", ""))
        if m:
            alvo_y = (int(m.group(2)) + int(m.group(4))) // 2
            break
if alvo_y is None:
    sys.exit(1)
for n in root.iter("node"):
    rid = n.attrib.get("resource-id", "")
    desc = n.attrib.get("content-desc", "")
    if "settings_button" in rid or (n.attrib.get("clickable") == "true" and re.search(r"Settings|Configura", desc, re.I)):
        m = m_bounds.match(n.attrib.get("bounds", ""))
        if m:
            y = (int(m.group(2)) + int(m.group(4))) // 2
            if abs(y - alvo_y) <= 80:
                print((int(m.group(1)) + int(m.group(3))) // 2, y)
                sys.exit(0)
sys.exit(1)
' <<<"$xml"); do
    if (( SECONDS >= limite )); then echo "Engrenagem de Foco Dev não encontrada" >&2; return 1; fi
    sleep 1
  done
  local x y
  read -r x y <<<"$coords"
  adb shell input tap "$x" "$y"
}

estado_switch_linha() {
  local titulo="$1"
  local xml
  xml=$(ui_dump) || return 1
  [[ -n "$xml" ]] || return 1
  python3 -c '
import re, sys, xml.etree.ElementTree as ET
padrao = re.compile(sys.argv[1], re.I)
m_bounds = re.compile(r"\[(\d+),(\d+)\]\[(\d+),(\d+)\]")
root = ET.fromstring(sys.stdin.read())
for n in root.iter("node"):
    if padrao.search(n.attrib.get("text", "")):
        m = m_bounds.match(n.attrib.get("bounds", ""))
        if not m:
            continue
        alvo_y = (int(m.group(2)) + int(m.group(4))) // 2
        for s in root.iter("node"):
            if s.attrib.get("checkable") == "true" or "Switch" in s.attrib.get("class", ""):
                ms = m_bounds.match(s.attrib.get("bounds", ""))
                if ms:
                    sy = (int(ms.group(2)) + int(ms.group(4))) // 2
                    if abs(sy - alvo_y) <= 120:
                        print(s.attrib.get("checked", "false"), (int(ms.group(1)) + int(ms.group(3))) // 2, sy)
                        sys.exit(0)
sys.exit(1)
' "$titulo" <<<"$xml"
}

configurar_vpn_orientada() {
  abrir_vpn
  tocar_engrenagem_vpn
  aguardar 10 texto_visivel 'Always-on VPN|VPN sempre ativa'
  local estado x y
  read -r estado x y <<<"$(estado_switch_linha 'Always-on VPN|VPN sempre ativa')"
  if [[ "$estado" != true ]]; then
    adb shell input tap "$x" "$y"
    sleep 1
    read -r estado _ _ <<<"$(estado_switch_linha 'Always-on VPN|VPN sempre ativa')"
  fi
  [[ "$estado" == true ]]

  local estado_lock xl yl
  read -r estado_lock xl yl <<<"$(estado_switch_linha 'Block connections without VPN|Bloquear conexões sem VPN')"
  if [[ "$estado_lock" == true ]]; then
    adb shell input tap "$xl" "$yl"
    sleep 1
    read -r estado_lock _ _ <<<"$(estado_switch_linha 'Block connections without VPN|Bloquear conexões sem VPN')"
  fi
  [[ "$estado_lock" == false ]]
  capturar a05-vpn-config-orientada
  echo "VPN orientada configurada: always_on=$estado lockdown=$estado_lock"
  adb shell input keyevent KEYCODE_HOME >/dev/null
}

abrir_info() {
  adb shell am start -W --activity-clear-task -a android.settings.APPLICATION_DETAILS_SETTINGS -d "package:$pacote" >/dev/null
}
abrir_acessibilidade() {
  adb shell am start -W --activity-clear-task -a android.settings.ACCESSIBILITY_SETTINGS >/dev/null
}
abrir_admin() {
  adb shell am start -W --activity-clear-task -n 'com.android.settings/.Settings\$DeviceAdminSettingsActivity' >/dev/null
}
abrir_vpn() {
  adb shell am start -W --activity-clear-task -a android.settings.VPN_SETTINGS >/dev/null
}
abrir_dns_particular() {
  adb shell am start -W --activity-clear-task -a android.settings.WIRELESS_SETTINGS >/dev/null
  aguardar 12 atividade 'com.android.settings/'
  scroll_e_tocar_texto 'Private DNS|DNS particular|DNS privado'
}
abrir_dev() {
  adb shell am start -W --activity-clear-task -a android.settings.APPLICATION_DEVELOPMENT_SETTINGS >/dev/null
}
abrir_data_hora() {
  adb shell am start -W --activity-clear-task -a android.settings.DATE_SETTINGS >/dev/null
}
abrir_redefinicao_fabrica() {
  adb shell am start -W --activity-clear-task -n 'com.android.settings/.Settings\$ResetDashboardActivity' >/dev/null
  aguardar 12 atividade 'com.android.settings/'
  scroll_e_tocar_texto 'Erase all data|Apagar todos os dados|Factory data reset|Redefinição de fábrica'
}

configuracao_livre() {
  "$1"
  aguardar 12 atividade 'com.android.settings/'
  aguardar 12 texto_visivel "$2"
  atividade 'com.android.settings/'
}

configuracao_bloqueada() {
  adb shell input keyevent KEYCODE_HOME >/dev/null
  "$1"
  aguardar 12 atividade '.BloqueioActivity'
  aguardar 10 texto_visivel 'Bloqueado até'
}

info='App info|Informações do (app|aplicativo)'
acess='Accessibility|Acessibilidade'
admin_titulo='Device admin|Apps? de administrador do dispositivo|Administradores do dispositivo'
vpn_titulo='VPN'
dns_titulo='Private DNS provider hostname|Nome do host do provedor de DNS|Select Private DNS mode'
dev_titulo='Developer options|Opções d[eo] desenvolvedor'
data_titulo='Date & time|Data e hora'
reset_titulo='Erase all data|Apagar todos os dados'

gradle --console=plain installDevDebug
adb shell appops set "$pacote" ACTIVATE_VPN allow
adb shell settings put secure enabled_accessibility_services "$acessibilidade"
adb shell settings put secure accessibility_enabled 1
adb shell settings put global development_settings_enabled 1
adb shell pm grant "$pacote" android.permission.POST_NOTIFICATIONS

# Item 1: orientação explícita compatível com R4 e configuração exata no emulador.
adb shell am start -W --activity-clear-top --activity-single-top -n "$componente.MainActivity" --ez orientar_vpn true >/dev/null
aguardar 15 texto_visivel 'Bloquear conexões sem VPN'
aguardar 10 texto_visivel 'DESLIGADO'
capturar a05-vpn-sempre-ativa
configurar_vpn_orientada
sem_vpn

# Item 2 (ANTES da sessão): todas as 8 páginas da seção 3.2 + fluxo UI de Device Admin + Forçar parada visível.
configuracao_livre abrir_info "$info"
aguardar 10 texto_visivel 'Force stop|Forçar parada'
capturar a05-info-antes
configuracao_livre abrir_acessibilidade "$acess"

adb shell dpm set-active-admin --user 0 "$admin"
aguardar 8 admin_ativo
configuracao_livre abrir_admin "$admin_titulo"
tocar_texto 'Foco Dev'
aguardar 10 texto_visivel 'Deactivate|Desativar'
capturar a05-admin-antes
adb shell input keyevent KEYCODE_BACK >/dev/null
adb shell input keyevent KEYCODE_HOME >/dev/null

configuracao_livre abrir_vpn "$vpn_titulo"
configuracao_livre abrir_dns_particular "$dns_titulo"
adb shell input keyevent KEYCODE_BACK >/dev/null
adb shell input keyevent KEYCODE_HOME >/dev/null
configuracao_livre abrir_dev "$dev_titulo"
configuracao_livre abrir_data_hora "$data_titulo"
configuracao_livre abrir_redefinicao_fabrica "$reset_titulo"
adb shell input keyevent KEYCODE_BACK >/dev/null
adb shell input keyevent KEYCODE_HOME >/dev/null
echo 'Antes_TodasPaginas32_Livres PASSOU'

# Item 4 (P2): DNS particular estrito validado em wlan0 + detecção na orientação + comportamento real e asserção no modo suportado.
adb shell settings put global private_dns_specifier dns.google
adb shell settings put global private_dns_mode hostname
[[ "$(global private_dns_mode)" == hostname && "$(global private_dns_specifier)" == dns.google ]]
aguardar 20 bash -c "adb shell dumpsys connectivity | grep -E 'InterfaceName: wlan0.*UsePrivateDns: true.*PrivateDnsServerName: dns\.google.*ValidatedPrivateDnsAddresses: \[[0-9]'"
adb shell dumpsys connectivity > "$saida/a05-dns-antes.txt"

adb shell am start -W --activity-clear-top --activity-single-top -n "$componente.MainActivity" --ez orientar_vpn true >/dev/null
aguardar 10 texto_visivel 'DNS particular estrito ativo \(dns\.google\)'
capturar a05-dns-estrito-aviso
adb shell input keyevent KEYCODE_HOME >/dev/null

antes_controle=$(timeout 15s bash -c "adb shell 'ping -c 1 -W 3 example.com'" 2>&1 || true)
antes=$(timeout 15s bash -c "adb shell 'ping -c 1 -W 3 instagram.com'" 2>&1 || true)
printf 'P2 antes example.com: %s\nP2 antes instagram.com: %s\n' "$antes_controle" "$antes"
[[ "$antes_controle" == *'PING example.com ('* ]]
[[ "$antes" == *'PING instagram.com ('* ]]

adb shell am start -W --activity-clear-top --activity-single-top -n "$componente.MainActivity" --ei sessao_min 5 >/dev/null
aguardar 15 bash -c "adb logcat -d -s FocoVpn:I | grep -F 'motivo=dns_particular_estrito'"
sem_vpn
aguardar 10 texto_visivel 'DNS particular estrito ativo'
controle_sem_tunel=$(timeout 15s bash -c "adb shell 'ping -c 1 -W 3 example.com'" 2>&1 || true)
[[ "$controle_sem_tunel" == *'PING example.com ('* ]]
echo 'P2_InicioRecusadoComDnsEstrito_ERedeLivre PASSOU'

adb shell settings put global private_dns_mode opportunistic
aguardar 15 bash -c "! adb shell dumpsys connectivity | grep -F 'PrivateDnsBroken'"
adb shell am start -W --activity-clear-top --activity-single-top -n "$componente.MainActivity" --ei sessao_min 5 --es bloquear_extra instagram.com --es bloquear_pacote br.foco.alvo >/dev/null
aguardar 25 vpn

adb shell am start -W --activity-clear-top --activity-single-top -n "$componente.MainActivity" --ei sessao_min 1 >/dev/null
aguardar 5 bash -c "adb logcat -d -s FocoVpn:I | grep -F 'iniciar(1 min): aceita=false motivo=ja_ativa'"
echo 'InicioDuplicado_RecusadoSemFila PASSOU'

controle_durante=$(timeout 15s bash -c "adb shell 'ping -c 1 -W 3 example.com'" 2>&1 || true)
durante=$(timeout 15s bash -c "adb shell 'ping -c 1 -W 3 instagram.com'" 2>&1 || true)
printf '%s\n' "$controle_durante" > "$saida/a05-dns-controle.txt"
resultado_dns=inconclusivo
if [[ "$durante" == *'PING instagram.com ('* ]]; then resultado_dns=resolveu
elif [[ "$durante" =~ (unknown.host|Name.or.service.not.known|bad.address) ]]; then resultado_dns=nao_resolveu; fi
printf 'P2 durante controle (example.com): %s\nP2 durante (instagram.com): %s\nP2 resultado: %s\n' \
  "$controle_durante" "$durante" "$resultado_dns"
adb shell dumpsys connectivity > "$saida/a05-dns-durante.txt"
if [[ "$controle_durante" != *'PING example.com ('* ]]; then
  echo 'FALHA P2: domínio livre example.com falhou durante a sessão' >&2
  exit 1
fi
if [[ "$resultado_dns" != nao_resolveu ]]; then
  echo "FALHA P2: instagram.com teve resultado $resultado_dns" >&2
  exit 1
fi
echo 'P2_DnsAutomatico_FiltragemSeletiva PASSOU'

# Item 2 (DURANTE a sessão): todas as 8 páginas da seção 3.2 bloqueadas.
falha=0
adb shell input keyevent KEYCODE_HOME >/dev/null
abrir_info
if aguardar 12 atividade '.BloqueioActivity' && aguardar 10 texto_visivel 'Bloqueado até'; then
  capturar a05-info-depois
  echo 'Trava_AbrirInfoDoApp_Fechada PASSOU'
else
  falha=1
  echo 'Trava_AbrirInfoDoApp_Fechada FALHOU'
  capturar a05-info-falha
  ui_dump > "$saida/a05-info-falha.xml"
  adb shell input keyevent KEYCODE_HOME
fi
# Uma alteração externa à interface protegida testa a degradação e a retomada da VPN.
adb shell settings put global private_dns_mode hostname
aguardar 15 bash -c "! adb shell ip -4 addr show | grep -F '10.77.0.2/'"
aguardar 10 bash -c "adb shell dumpsys notification --noredact | grep -F 'VPN pausada por DNS particular estrito'"
controle_em_degradacao=$(timeout 15s bash -c "adb shell 'ping -c 1 -W 3 example.com'" 2>&1 || true)
[[ "$controle_em_degradacao" == *'PING example.com ('* ]]
adb shell am start -W -n br.foco.alvo/.AlvoActivity >/dev/null
aguardar 12 atividade '.BloqueioActivity'
adb shell settings put global private_dns_mode opportunistic
aguardar 20 vpn
aguardar 15 bash -c "adb shell 'ping -c 1 -W 3 instagram.com' 2>&1 | grep -E 'unknown host|Name or service not known|bad address'"
echo 'P2_MudancaExterna_PreservaSessaoERetomaVpn PASSOU'

configuracao_bloqueada abrir_acessibilidade
capturar a05-acessibilidade-depois
echo 'Trava_AbrirAcessibilidade_Fechada PASSOU'

configuracao_bloqueada abrir_admin
capturar a05-admin-depois
echo 'Trava_AbrirAdmin_Fechada PASSOU'

configuracao_bloqueada abrir_vpn
echo 'Trava_AbrirVpn_Fechada PASSOU'

configuracao_bloqueada abrir_dns_particular
capturar a05-dns-particular-depois
echo 'Trava_AbrirDnsParticular_Fechada PASSOU'

configuracao_bloqueada abrir_dev
echo 'Trava_AbrirOpcoesDesenvolvedor_Fechada PASSOU'

configuracao_bloqueada abrir_data_hora
echo 'Trava_AbrirDataHora_Fechada PASSOU'

configuracao_bloqueada abrir_redefinicao_fabrica
capturar a05-redefinicao-depois
echo 'Trava_AbrirRedefinicaoFabrica_Fechada PASSOU'

# Item 2 (Provas negativas DURANTE a sessão): página inofensiva + Informações de outro app NÃO são bloqueadas.
adb shell am start -W --activity-clear-task -a android.settings.DISPLAY_SETTINGS >/dev/null
aguardar 12 atividade 'com.android.settings/'
aguardar 12 texto_visivel 'Display|Tela'
sleep 1
atividade 'com.android.settings/'
capturar a05-inofensiva-tela-durante
echo 'ProvaNegativa_PaginaInofensivaAberta PASSOU'

adb shell am start -W --activity-clear-task -a android.settings.APPLICATION_DETAILS_SETTINGS -d "package:com.android.chrome" >/dev/null
aguardar 12 atividade 'com.android.settings/'
aguardar 12 texto_visivel 'Chrome'
sleep 1
atividade 'com.android.settings/'
capturar a05-outro-app-info-durante
echo 'ProvaNegativa_InfoOutroAppAberta PASSOU'

if retorno=$(adb uninstall "$pacote" 2>&1); then
  echo "Desinstalação indevida: $retorno"; exit 1
fi
echo "$retorno"
[[ "$retorno" == *DELETE_FAILED_DEVICE_POLICY_MANAGER* ]]
aguardar 8 admin_ativo
echo 'Trava_DesinstalarFalha PASSOU'

inicio=$(date +%s%3N)
adb reboot
timeout 100s adb wait-for-device
aguardar 100 boot_concluido
boot=$(date +%s%3N)
adb shell input keyevent KEYCODE_WAKEUP
adb shell wm dismiss-keyguard
reboot_ok=1
aguardar 60 vpn || reboot_ok=0
tun=$(date +%s%3N)
aguardar 25 bash -c "adb logcat -d -s FocoBoot:I | grep -F 'sessão ativa restaurada no boot'" || reboot_ok=0
adb logcat -d -s FocoBoot:I FocoVpn:V FocoSessao:I > "$saida/a05-reboot-logcat.txt"
grep -F 'sessão ativa restaurada no boot' "$saida/a05-reboot-logcat.txt" || reboot_ok=0
adb shell am start -W -n br.foco.alvo/.AlvoActivity >/dev/null
aguardar 12 atividade '.BloqueioActivity' || reboot_ok=0
aguardar 10 texto_visivel 'Bloqueado até' || reboot_ok=0
bloqueio=$(date +%s%3N)
capturar a05-reboot-bloqueio
if (( reboot_ok )); then
printf 'Trava_RebootReaplica PASSOU reboot_ms=%s boot_ate_vpn_ms=%s boot_ate_bloqueio_verificado_ms=%s\n' \
  "$((boot-inicio))" "$((tun-boot))" "$((bloqueio-boot))"

else
  echo 'Trava_RebootReaplica FALHOU'
  falha=1
fi
# Item 1 & Item 2 (DEPOIS do fim): R4 sem intervenção manual com VPN orientada + todas as páginas livres + remoção UI do admin.
aguardar 320 sem_vpn

pos_livre=$(timeout 15s bash -c "adb shell 'ping -c 1 -W 3 example.com'" 2>&1 || true)
pos_instagram=$(timeout 15s bash -c "adb shell 'ping -c 1 -W 3 instagram.com'" 2>&1 || true)
printf 'R4 pós-sessão example.com: %s\nR4 pós-sessão instagram.com: %s\n' "$pos_livre" "$pos_instagram"
[[ "$pos_livre" == *'PING example.com ('* ]]
[[ "$pos_instagram" == *'PING instagram.com ('* ]]

adb shell am start -W -a android.intent.action.VIEW -d 'https://example.com/' -p com.android.chrome >/dev/null
aguardar 20 texto_visivel 'Example Domain'
capturar a05-r4-rede-apos-sessao
echo 'R4_ConectividadeLivreSemIntervencao PASSOU'

configuracao_livre abrir_info "$info"
capturar a05-info-fim
configuracao_livre abrir_acessibilidade "$acess"
capturar a05-acessibilidade-fim
configuracao_livre abrir_vpn "$vpn_titulo"
configuracao_livre abrir_dns_particular "$dns_titulo"
adb shell input keyevent KEYCODE_BACK >/dev/null
adb shell input keyevent KEYCODE_HOME >/dev/null
configuracao_livre abrir_dev "$dev_titulo"
configuracao_livre abrir_data_hora "$data_titulo"
configuracao_livre abrir_redefinicao_fabrica "$reset_titulo"
adb shell input keyevent KEYCODE_BACK >/dev/null
adb shell input keyevent KEYCODE_HOME >/dev/null

configuracao_livre abrir_admin "$admin_titulo"
tocar_texto 'Foco Dev'
aguardar 10 texto_visivel 'Deactivate|Desativar'
tocar_texto 'Deactivate|Desativar'
sem_admin() { ! admin_ativo; }
aguardar 15 sem_admin
capturar a05-admin-fim
echo 'Fim_TudoLiberado PASSOU'

adb uninstall "$pacote" | grep -Fx Success
echo 'Cleanup: desinstalação sem administrador PASSOU'
exit "$falha"

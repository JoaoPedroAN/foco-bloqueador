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
    adb logcat -d -s FocoBoot:I FocoVpn:I FocoSessao:I A05Prova:I > "$saida/a05-logcat-falha.txt" || true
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
texto_visivel() {
  adb shell uiautomator dump /data/local/tmp/a05-ui.xml >/dev/null 2>&1 &&
    adb shell cat /data/local/tmp/a05-ui.xml | grep -Ei "$1" >/dev/null
}
abrir_info() {
  adb shell am start -W -a android.settings.APPLICATION_DETAILS_SETTINGS -d "package:$pacote" >/dev/null
}
abrir_acessibilidade() {
  adb shell am start -W -a android.settings.ACCESSIBILITY_SETTINGS >/dev/null
}
configuracao_livre() {
  "$1"
  aguardar 12 atividade 'com.android.settings/'
  aguardar 12 texto_visivel "$2"
  atividade 'com.android.settings/'
}
info='App info|Informações do (app|aplicativo)'
acess='Accessibility|Acessibilidade'

gradle --console=plain installDevDebug
adb shell appops set "$pacote" ACTIVATE_VPN allow
adb shell settings put secure enabled_accessibility_services "$acessibilidade"
adb shell settings put secure accessibility_enabled 1
adb shell pm grant "$pacote" android.permission.POST_NOTIFICATIONS
adb shell am start -W --activity-clear-top --activity-single-top -n "$componente.MainActivity" --ez orientar_vpn true >/dev/null
aguardar 15 texto_visivel 'Bloquear conexões sem VPN'
capturar a05-vpn-sempre-ativa

configuracao_livre abrir_info "$info"
capturar a05-info-antes
configuracao_livre abrir_acessibilidade "$acess"
adb shell dpm set-active-admin --user 0 "$admin"
aguardar 8 admin_ativo

adb shell settings put global private_dns_specifier dns.google
adb shell settings put global private_dns_mode hostname
[[ "$(global private_dns_mode)" == hostname && "$(global private_dns_specifier)" == dns.google ]]
# Registrar se o transporte estrito está validado no emulador antes da sessão.
adb shell dumpsys connectivity > "$saida/a05-dns-antes.txt"
timeout 15s adb shell 'ping -c 1 -W 2 example.com' > "$saida/a05-dns-controle.txt" 2>&1 || true
antes=$(timeout 15s bash -c "adb shell 'ping -c 1 -W 2 instagram.com'" 2>&1 || true)
printf 'P2 antes (hostname=dns.google): %s\n' "$antes"
adb shell am start -W --activity-clear-top --activity-single-top -n "$componente.MainActivity" --ei sessao_min 3 --es bloquear_extra instagram.com --es bloquear_pacote br.foco.alvo >/dev/null
aguardar 25 vpn
durante=$(timeout 15s bash -c "adb shell 'ping -c 1 -W 2 instagram.com'" 2>&1 || true)
resultado_dns=inconclusivo
if [[ "$durante" == *'PING instagram.com ('* ]]; then resultado_dns=resolveu
elif [[ "$antes" == *'PING instagram.com ('* && "$durante" =~ (unknown.host|Name.or.service.not.known|bad.address) ]]; then resultado_dns=nao_resolveu; fi
printf 'P2 durante: %s\nP2 resultado: %s\n' "$durante" "$resultado_dns"
adb shell dumpsys connectivity > "$saida/a05-dns-durante.txt"
adb shell settings put global private_dns_mode off

abrir_info
aguardar 12 atividade '.BloqueioActivity'
aguardar 10 texto_visivel 'Bloqueado até'
capturar a05-info-depois
echo 'Trava_AbrirInfoDoApp_Fechada PASSOU'
abrir_acessibilidade
aguardar 12 atividade '.BloqueioActivity'
aguardar 10 texto_visivel 'Bloqueado até'
capturar a05-acessibilidade-depois
echo 'Trava_AbrirAcessibilidade_Fechada PASSOU'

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
aguardar 40 vpn
tun=$(date +%s%3N)
adb logcat -d -s FocoBoot:I FocoVpn:I FocoSessao:I > "$saida/a05-reboot-logcat.txt"
grep -F 'sessão ativa restaurada no boot' "$saida/a05-reboot-logcat.txt"
adb shell am start -W -n br.foco.alvo/.AlvoActivity >/dev/null
aguardar 12 atividade '.BloqueioActivity'
aguardar 10 texto_visivel 'Bloqueado até'
bloqueio=$(date +%s%3N)
capturar a05-reboot-bloqueio
printf 'Trava_RebootReaplica PASSOU reboot_ms=%s boot_ate_vpn_ms=%s boot_ate_bloqueio_verificado_ms=%s\n' \
  "$((boot-inicio))" "$((tun-boot))" "$((bloqueio-boot))"

aguardar 220 sem_vpn
configuracao_livre abrir_info "$info"
capturar a05-info-fim
configuracao_livre abrir_acessibilidade "$acess"
capturar a05-acessibilidade-fim
echo 'Fim_TudoLiberado PASSOU'
adb shell am start -W --activity-clear-top --activity-single-top -n "$componente.MainActivity" --ez remover_admin_dev true >/dev/null
sem_admin() { ! admin_ativo; }
aguardar 15 sem_admin
adb uninstall "$pacote" | grep -Fx Success
echo 'Cleanup: desinstalação sem administrador PASSOU'

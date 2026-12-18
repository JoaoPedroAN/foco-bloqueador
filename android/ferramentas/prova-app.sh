#!/usr/bin/env bash
# As capturas vêm das mesmas sessões dos testes. Preservar a saída mesmo se o Gradle falhar.
set -eu -o pipefail
if [[ "${GITHUB_ACTIONS:-}" != "true" ]]; then
  echo "Somente no emulador do Actions" >&2
  exit 1
fi
saida="$1"
mkdir -p "$saida"
adb shell mkdir -p /data/local/tmp/a03
adb shell settings put global hide_error_dialogs 1 >/dev/null 2>&1 || true
adb shell settings put secure anr_show_background 0 >/dev/null 2>&1 || true
adb shell input keyevent KEYCODE_WAKEUP >/dev/null 2>&1 || true
adb shell wm dismiss-keyguard >/dev/null 2>&1 || true
adb shell am broadcast -a android.intent.action.CLOSE_SYSTEM_DIALOGS >/dev/null 2>&1 || true
resultado=0
gradle --console=plain connectedDevDebugAndroidTest 2>&1 | tee "$saida/instrumentados.log" || resultado=$?
adb logcat -d -s A03Alvo:I A03Prova:I FocoVpn:I FocoSessao:I AndroidRuntime:E | tee "$saida/logcat-app.txt"
adb pull /data/local/tmp/a03/. "$saida/"
if (( resultado )); then exit "$resultado"; fi
for caso in frio aquecido; do
  grep -q "caso=$caso .*atrasoMs=" "$saida/logcat-app.txt"
done
for nome in 03a-app-antes-da-sessao 03-recurso-funcionando-frio 03-recurso-funcionando-aquecido 03b-notificacao-sessao 03c-app-fora-da-lista-abre 03d-app-depois-do-fim; do
  test -s "$saida/$nome.png"
done

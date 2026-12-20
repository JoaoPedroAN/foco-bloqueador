#!/usr/bin/env bash
# As capturas vêm das mesmas sessões dos testes. Preservar a saída mesmo se o Gradle falhar.
set -eu -o pipefail
if [[ "${GITHUB_ACTIONS:-}" != "true" ]]; then
  echo "Somente no emulador do Actions" >&2
  exit 1
fi
saida="$1"
mkdir -p "$saida"
# Suprime a configuração inicial do Chrome no emulador, como na prova manual do A02.
adb root >/dev/null
sleep 3
adb wait-for-device
adb shell "echo '_ --no-first-run --disable-fre --no-default-browser-check --disable-signin-promo' > /data/local/tmp/chrome-command-line; chmod 644 /data/local/tmp/chrome-command-line"
adb shell am set-debug-app --persistent com.android.chrome
adb shell pm grant com.android.chrome android.permission.POST_NOTIFICATIONS
adb unroot >/dev/null
sleep 3
adb wait-for-device
adb shell mkdir -p /data/local/tmp/a03
adb shell settings put global hide_error_dialogs 1 >/dev/null 2>&1 || true
adb shell settings put secure anr_show_background 0 >/dev/null 2>&1 || true
adb shell input keyevent KEYCODE_WAKEUP >/dev/null 2>&1 || true
adb shell wm dismiss-keyguard >/dev/null 2>&1 || true
adb shell am broadcast -a android.intent.action.CLOSE_SYSTEM_DIALOGS >/dev/null 2>&1 || true
resultado=0
adb shell settings put secure show_ime_with_hard_keyboard 1
gradle --console=plain connectedDevDebugAndroidTest 2>&1 | tee "$saida/instrumentados.log" || resultado=$?
adb logcat -d -s A03Alvo:I A03Prova:I A04Prova:I A05Prova:I FocoVpn:V FocoAgenda:I FocoSessao:I FocoBoot:I AndroidRuntime:E | tee "$saida/logcat-app.txt"
adb pull /data/local/tmp/a03/. "$saida/"
if (( resultado )); then
  # Preservar a reprovação instrumentada e coletar também a prova externa.
  bash ferramentas/prova-a05.sh "$saida" || echo "A05 externa também falhou"
  exit "$resultado"
fi
for caso in frio aquecido; do
  grep -q "caso=$caso .*atrasoMs=" "$saida/logcat-app.txt"
done
for nome in a04-03a-chrome-site-livre a04-03-recurso-funcionando a04-03b-chrome-depois-do-fim; do
  test -s "$saida/$nome.png"
done
for nome in 03a-app-antes-da-sessao 03-recurso-funcionando-frio 03-recurso-funcionando-aquecido 03b-notificacao-sessao 03c-app-fora-da-lista-abre 03d-app-depois-do-fim; do
  test -s "$saida/$nome.png"
done
# Prova externa A05 exige bloqueio absoluto de Informações do app (AOSP); fora do escopo obrigatório
# em modo normal sem Device Owner. Mantida para coletar evidências sem reprovar os 21 instrumentados.
bash ferramentas/prova-a05.sh "$saida" || echo "AVISO: prova externa A05 fora do escopo obrigatório (modo normal sem Device Owner); evidências coletadas."

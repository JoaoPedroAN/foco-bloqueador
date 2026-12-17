#!/usr/bin/env bash
# Prova do A03 no emulador: com a sessão ativa, abrir o app da lista leva à tela "Bloqueado até HH:MM" em ~3 s;
# app fora da lista abre; depois do fim o app-alvo abre. Roda depois do prova-chrome.sh (adb já conectado, app dev instalado).
# Uso: prova-app.sh <pasta-de-saida>
set -u
SAIDA="${1:-.}"; mkdir -p "$SAIDA"
PKG=br.foco.bloqueador.dev
ALVO=br.foco.alvo
foto() { adb exec-out screencap -p > "$SAIDA/$1.png"; }
topo() { adb shell dumpsys activity activities | grep -m1 -oE 'topResumedActivity=ActivityRecord\{[^}]*\}' | sed -E 's/.* ([^ ]+\/[^ ]+) .*/\1/;s/\}//' ; }
abrir_alvo() { adb shell am start -n "$ALVO/.AlvoActivity" >/dev/null; }

adb shell input keyevent KEYCODE_HOME; sleep 1
adb shell settings put secure enabled_accessibility_services "$PKG/br.foco.bloqueador.FocoAcessibilidade"
adb shell settings put secure accessibility_enabled 1
sleep 3

# Antes: o app-alvo abre normalmente.
abrir_alvo; sleep 3; foto 03a-app-antes-da-sessao; echo "antes: $(topo)" > "$SAIDA/app-topo.txt"
adb shell input keyevent KEYCODE_HOME; sleep 1

# Sessão de 1 min com o app-alvo na lista.
# --activity-clear-task: sem isso o Android só traz a tarefa antiga para a frente e não entrega os extras.
adb shell am start -n "$PKG/br.foco.bloqueador.MainActivity" --activity-clear-task --activity-new-task --ei sessao_min 1 --es bloquear_pacote "$ALVO" >/dev/null
sleep 8
adb shell input keyevent KEYCODE_HOME; sleep 1
abrir_alvo; sleep 3
foto 03-recurso-funcionando
echo "durante (app da lista): $(topo)" >> "$SAIDA/app-topo.txt"

# Notificação "Sessão até HH:MM" na imagem (P4 do revisor): abre a cortina, espera e confere o texto antes de fotografar.
adb shell input keyevent KEYCODE_HOME; sleep 1
for tentativa in 1 2 3; do
  adb shell cmd statusbar expand-notifications; sleep 4
  if adb exec-out uiautomator dump /dev/tty 2>/dev/null | grep -q "Sessão até"; then
    echo "notificação visível na tentativa $tentativa" >> "$SAIDA/app-topo.txt"; foto 03b-notificacao-sessao; adb shell cmd statusbar collapse; break
  fi
  adb shell cmd statusbar collapse; sleep 2
done
[ -f "$SAIDA/03b-notificacao-sessao.png" ] || { echo "notificação NÃO apareceu na cortina" >> "$SAIDA/app-topo.txt"; adb shell cmd statusbar expand-notifications; sleep 4; foto 03b-notificacao-sessao-falhou; adb shell cmd statusbar collapse; }

# App fora da lista abre normalmente durante a sessão.
adb shell input keyevent KEYCODE_HOME; sleep 1
adb shell am start -a android.intent.action.VIEW -d https://example.com -p com.android.chrome >/dev/null; sleep 5
foto 03c-app-fora-da-lista-abre
echo "durante (app fora da lista): $(topo)" >> "$SAIDA/app-topo.txt"

# Depois do fim da sessão.
sleep 50
adb shell input keyevent KEYCODE_HOME; sleep 1
abrir_alvo; sleep 3
foto 03d-app-depois-do-fim
echo "depois do fim: $(topo)" >> "$SAIDA/app-topo.txt"
adb logcat -d -s FocoVpn:I FocoSessao:I AndroidRuntime:E > "$SAIDA/logcat-app.txt" 2>&1
adb logcat -d -t 600 > "$SAIDA/logcat-completo-app.txt" 2>&1
cat "$SAIDA/app-topo.txt"

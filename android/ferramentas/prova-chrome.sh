#!/usr/bin/env bash
# Prova do A02 no emulador: com a sessão ativa o Chrome NÃO abre instagram.com e abre um site livre;
# depois do fim, instagram.com volta a abrir. Roda dentro do emulador-runner (adb já conectado).
# Uso: prova-chrome.sh <pasta-de-saida>
set -u
SAIDA="${1:-.}"; mkdir -p "$SAIDA"
PKG=br.foco.bloqueador.dev
CHROME=com.android.chrome
foto() { adb exec-out screencap -p > "$SAIDA/$1.png"; }
chrome() { adb shell am start -a android.intent.action.VIEW -d "$1" -p "$CHROME" >/dev/null; }
texto() { adb exec-out uiautomator dump /dev/tty 2>/dev/null | grep -oE '(text|content-desc)="[^"]{3,}"' | head -40 > "$SAIDA/$1.txt"; }

# Fecha o aviso "Chrome notifications make things easier" (e parecidos) se aparecer: toca em "No thanks".
dispensar() {
  for _ in 1 2 3; do
    adb exec-out uiautomator dump /dev/tty 2>/dev/null > "$SAIDA/ui-tmp.xml"
    local alvo
    alvo=$(python3 - "$SAIDA/ui-tmp.xml" <<'PY'
import re, sys
xml = open(sys.argv[1], encoding="utf-8", errors="ignore").read()
for nome in ("Wait", "No thanks", "Use without an account", "Not now", "No, thanks"):
    m = re.search(r'text="' + re.escape(nome) + r'"[^>]*bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"', xml)
    if m:
        a, b, c, d = map(int, m.groups())
        print((a + c) // 2, (b + d) // 2)
        break
PY
)
    [ -z "$alvo" ] && break
    adb shell input tap $alvo; sleep 2
  done
  rm -f "$SAIDA/ui-tmp.xml"
}

# Chrome sem telas de boas-vindas (o emulador google_apis permite adb root).
adb root >/dev/null 2>&1; sleep 3; adb wait-for-device
adb shell "echo '_ --no-first-run --disable-fre --no-default-browser-check --disable-signin-promo' > /data/local/tmp/chrome-command-line; chmod 755 /data/local/tmp/chrome-command-line"
adb shell settings put global hide_error_dialogs 1 >/dev/null 2>&1   # sem janelas de "não está respondendo" por cima do Chrome
sleep 20 # deixa o emulador respirar depois dos testes
adb shell am set-debug-app --persistent "$CHROME" >/dev/null 2>&1
adb shell pm clear "$CHROME" >/dev/null 2>&1
adb shell pm grant "$CHROME" android.permission.POST_NOTIFICATIONS >/dev/null 2>&1
adb shell appops set "$PKG" ACTIVATE_VPN allow
adb shell pm grant "$PKG" android.permission.POST_NOTIFICATIONS
adb shell input keyevent KEYCODE_WAKEUP; adb shell wm dismiss-keyguard 2>/dev/null

# 1) Antes da sessão: instagram.com abre normalmente.
chrome "https://www.instagram.com/"; sleep 14; dispensar; sleep 1; foto 03a-antes-da-sessao; texto 03a-antes-da-sessao

# 2) Sessão de 1 min com instagram.com na lista.
adb shell am start -n "$PKG/br.foco.bloqueador.MainActivity" --ei sessao_min 1 --es bloquear_extra instagram.com >/dev/null
sleep 12
adb logcat -d -s FocoVpn:I > "$SAIDA/logcat-foco.txt" 2>&1
chrome "https://instagram.com/"; sleep 14; dispensar; sleep 1; foto 03-recurso-funcionando; texto 03-recurso-funcionando
chrome "https://example.com/"; sleep 10; dispensar; sleep 1; foto 03c-site-livre-abre; texto 03c-site-livre-abre
adb shell dumpsys notification --noredact | grep -E "Sess.o at|pkg=br.foco" | head -6 > "$SAIDA/03b-notificacao-dumpsys.txt"
adb shell cmd statusbar expand-notifications; sleep 2; foto 03b-notificacao; adb shell cmd statusbar collapse

# 3) Depois do fim (1 min): instagram.com volta (host diferente para não pegar cache do Chrome).
sleep 45
chrome "https://www.instagram.com/?depois=1"; sleep 14; dispensar; sleep 1; foto 03d-depois-do-fim; texto 03d-depois-do-fim
adb logcat -d -s FocoVpn:I > "$SAIDA/logcat-foco.txt" 2>&1
adb shell pm list packages | grep -i chrome > "$SAIDA/chrome-instalado.txt"

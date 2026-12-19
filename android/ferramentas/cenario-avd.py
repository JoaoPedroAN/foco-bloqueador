"""Provas de tempo real em AVD efêmero do Actions."""
import datetime as dt
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time

import xml.etree.ElementTree as ET

if os.getenv("GITHUB_ACTIONS") != "true":
    raise SystemExit("Exclusivo do Actions")

out = Path(sys.argv[1])
pkg = "br.foco.bloqueador.dev"
component = pkg + "/br.foco.bloqueador."
main = component + "MainActivity"


def adb(*args, check=True, timeout=30):
    return subprocess.run(["adb", *args], check=check, timeout=timeout,
                          stdout=subprocess.PIPE).stdout


def sh(cmd):
    return adb("shell", cmd, check=False).decode().strip()


if sh("getprop ro.kernel.qemu") != "1" or not adb("get-serialno").startswith(b"emulator-"):
    raise SystemExit("AVD obrigatório")


def log(msg):
    line = f"{dt.datetime.now(dt.timezone.utc).isoformat()} {msg}"
    print(line, flush=True)
    with (out / "prova.log").open("a") as stream:
        print(line, file=stream)


def wait(fn, seconds=20):
    limit = time.monotonic() + seconds
    while not fn():
        if time.monotonic() >= limit:
            raise TimeoutError(f"linha {fn.__code__.co_firstlineno}")
        time.sleep(1)


def photo(name):
    (out / (name + ".png")).write_bytes(adb("exec-out", "screencap", "-p"))


def vpn():
    return "10.77.0.2/" in sh("ip -4 addr show")


def resolves(domain):
    return "PING " + domain + " (" in sh("ping -c 1 -W 2 " + domain)


def state():
    return json.loads(sh("run-as " + pkg + " cat files/sessao.json"))


def logs():
    return sh("logcat -d -s FocoAgenda:I FocoVpn:I FocoBoot:I FocoSessao:I")


def boot():
    adb("reboot")
    adb("wait-for-device", timeout=150)
    wait(lambda: sh("getprop sys.boot_completed") == "1", 150)
    sh("input keyevent KEYCODE_WAKEUP; wm dismiss-keyguard")


def prepare():
    sh("appops set " + pkg + " ACTIVATE_VPN allow")
    sh("pm grant " + pkg + " android.permission.POST_NOTIFICATIONS")


def offline(reboot=True):
    prepare()
    sh("cmd connectivity airplane-mode enable")
    sh("svc wifi disable; svc data disable")
    wait(lambda: sh("settings get global airplane_mode_on") == "1")
    log(sh("ip -4 route show table all"))
    wait(lambda: not sh("ip -4 route show table all | grep -E '^default .*dev (wlan|rmnet|eth)'"))
    assert not resolves("example.com")
    sh(f"am start -W -n {main} --ei sessao_min 4 --es bloquear_extra instagram.com --es bloquear_pacote br.foco.alvo")
    wait(vpn)
    initial = state()
    assert initial["iniciadaSemRede"] and initial["duracaoSegundos"] == 240
    log("início sem rede")
    photo("offline-inicio")
    log("fim salvo=" + initial["fimUtc"])
    if reboot:
        boot()
        log("sistema iniciado, aguardando receptor")
        wait(lambda: "evento=android.intent.action.BOOT_COMPLETED" in logs(), 100)
        wait(vpn, 30)
        assert state()["fimUtc"] == initial["fimUtc"] and not resolves("example.com")
        log("reboot offline preservou o fim salvo")
    sh("cmd connectivity airplane-mode disable; svc wifi disable; svc data enable")
    def mobile():
        routes = sh("ip -4 route show table all | grep '^default '")
        for line in sh("dumpsys connectivity").splitlines():
            if "NetworkAgentInfo{" in line and "ni{MOBILE[" in line and "] CONNECTED" in line:
                interface = re.search(r"InterfaceName: (\w+)", line)
                if interface and "dev " + interface[1] + " " in routes and "dev wlan" not in routes:
                    log("LTE no AVD via " + interface[1])
                    return True
        return False
    wait(mobile, 45)
    wait(lambda: resolves("example.com"), 35)
    assert vpn()
    assert "unknown host" in sh("ping -c 1 -W 2 instagram.com 2>&1")
    log("dados móveis com DNS seletivo")
    sh("svc wifi enable")
    wait(lambda: "wlan0" in sh("ip -4 route show table all | grep -E '^default .*dev (wlan|rmnet|eth)'"), 35)
    sh("svc data disable")
    wait(lambda: resolves("example.com"), 30)
    assert vpn()
    assert "unknown host" in sh("ping -c 1 -W 2 instagram.com 2>&1")
    log("Wi-Fi com DNS seletivo")
    wait(lambda: not state()["iniciadaSemRede"], 65)
    state_end = state()["fimUtc"]
    log("hora de rede ressincronizada, fim=" + state_end)
    wait(lambda: not vpn(), 255)
    end = dt.datetime.fromisoformat(state_end.replace("Z", "+00:00")).timestamp()
    assert end - 5 <= int(sh("date +%s")) <= end + 30
    assert resolves("instagram.com") and resolves("example.com")
    log("R4 após início offline")
    photo("rede-livre")


def nodes():
    text = sh("uiautomator dump /data/local/tmp/ui.xml >/dev/null && cat /data/local/tmp/ui.xml")
    return list(ET.fromstring(text).iter("node")) if text.startswith("<") else []


def tap(n):
    l, t, r, b = map(int, re.findall(r"\d+", n.get("bounds")))
    sh(f"input tap {(l+r)//2} {(t+b)//2}")
    time.sleep(.6)


def click(label):
    for _ in range(7):
        for n in nodes():
            if n.get("text") == label:
                tap(n)
                return
        sh("input swipe 350 1000 350 550 350")
    raise AssertionError(label)


def alarm():
    # O AVD da agenda não herda a lista da sessão offline.
    fixture = {"grupos": [{"id": "agenda", "nome": "Agenda", "ativo": True,
                           "dominios": ["instagram.com"], "pacotesAndroid": ["br.foco.alvo"]}]}
    adb("shell", "run-as " + pkg + " mkdir -p files")
    adb("shell", f"echo '{json.dumps(fixture)}' | run-as {pkg} tee files/lista.json")
    assert json.loads(sh("run-as " + pkg + " cat files/lista.json")) == fixture
    prepare()
    sh("appops set " + pkg + " SCHEDULE_EXACT_ALARM allow")
    sh("settings put secure enabled_accessibility_services " + component + "FocoAcessibilidade")
    sh("settings put secure accessibility_enabled 1")
    time.sleep(3)
    sh("am start -W -n " + main)
    click("VPN: verificar se necessário")
    click("Continuar para VPN")
    sh("input swipe 340 350 340 1100 350")
    click("Horários")
    sh("input swipe 350 1050 350 250 350")
    start = (int(sh("date +%s")) // 60 + 3) * 60
    end = start + 300
    for index, stamp in enumerate([start, end]):
        fields = [n for n in nodes() if n.get("class") == "android.widget.EditText"]
        tap(fields[index])
        value = sh(f"date -d @{stamp} +%H:%M")
        assert re.fullmatch(r"\d\d:\d\d", value)
        sh("input keyevent KEYCODE_MOVE_END; input keyevent 67 67 67 67 67; input text " + value)
        if "mInputShown=true" in sh("dumpsys input_method"):
            sh("input keyevent BACK")
    click("Salvar horário")
    wait(lambda: "exato programado=" in logs())
    photo("agenda-real")
    log(f"programado {start} a {end}")
    sh("input keyevent HOME")
    wait(lambda: "Worker tentativa=" in logs(), 60)
    (out / "antes-boot.txt").write_text(logs())
    assert not vpn()
    boot()
    wait(lambda: "evento=android.intent.action.BOOT_COMPLETED" in logs(), 45)
    assert not vpn()
    log("reboot antes da janela")
    wait(vpn, 210)
    assert start - 5 <= int(sh("date +%s")) <= start + 30
    assert "evento=alarme" in logs()
    log("túnel após alarme")
    sh("am start -W -n br.foco.alvo/.AlvoActivity")
    try:
        wait(lambda: any("Bloqueado até" in n.get("text", "") for n in nodes()))
        log("bloqueio observado")
        blocked = True
    except TimeoutError:
        blocked = False
        log("bloqueio ausente, prosseguindo até expiração")
    photo("agenda-bloqueio")
    wait(lambda: not vpn(), 330)
    assert end - 5 <= int(sh("date +%s")) <= end + 30
    wait(lambda: logs().count("evento=alarme") >= 2)
    assert resolves("example.com") and resolves("instagram.com")
    log("fim natural e R4")
    sh("am start -W -n br.foco.alvo/.AlvoActivity")
    time.sleep(3)
    assert "br.foco.alvo/" in sh("dumpsys activity activities | grep topResumedActivity")
    photo("agenda-livre")
    assert blocked


scenario = {"offline": offline, "rede": lambda: offline(False), "agenda": alarm}[sys.argv[2]]
try:
    scenario()
except Exception:
    import traceback
    log(traceback.format_exc())
    log(sh("appops get " + pkg + " ACTIVATE_VPN"))
    log(sh("dumpsys activity broadcasts | grep -i foco | tail -20"))
    photo("erro")
    raise
finally:
    (out / "eventos.txt").write_text(logs())
    (out / "rotas.txt").write_text(sh("ip route show table all"))

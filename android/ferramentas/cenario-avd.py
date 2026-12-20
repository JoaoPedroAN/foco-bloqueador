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
    log("reiniciando AVD")
    adb("reboot")
    adb("wait-for-device", timeout=150)
    wait(lambda: sh("getprop sys.boot_completed") == "1", 150)
    log("sys.boot_completed=1 uptime=" + sh("cat /proc/uptime"))
    sh("input keyevent KEYCODE_WAKEUP; wm dismiss-keyguard")


def prepare():
    sh("appops set " + pkg + " ACTIVATE_VPN allow")
    sh("pm grant " + pkg + " android.permission.POST_NOTIFICATIONS")


def boot_snapshot(stage):
    # Observação passiva: não iniciar o app nem reenviar broadcasts.
    status = sh(f"dumpsys package {pkg} | grep -E 'User 0:|RECEIVE_BOOT_COMPLETED:'")
    process = sh("pidof " + pkg)
    events = sh("logcat -b events -d | grep -F '" + pkg + "' | grep -E 'am_proc_start|am_proc_died|am_crash|am_anr' | tail -12")
    (out / f"pacote-{stage}.txt").write_text(f"{status}\npid={process}\n{events}\n")


def observe_boot(initial, check):
    boot_snapshot("antes")
    boot()
    start = time.monotonic()
    boot_snapshot("sistema")
    seen = {}
    while True:
        events = logs()
        signals = {
            "desbloqueio": "RUNNING_UNLOCKED" in sh("am get-started-user-state 0"),
            "agenda": "evento=android.intent.action.BOOT_COMPLETED" in events,
            "sessão": "sessão ativa restaurada no boot" in events,
            "túnel": vpn(),
        }
        elapsed = time.monotonic() - start
        for key, present in signals.items():
            if present and key not in seen:
                seen[key] = elapsed
                log(f"primeira observação {key} +{elapsed:.2f}s")
        if all(signals.values()) or elapsed >= 100:
            break
        time.sleep(1)
    for key in signals:
        check(key, lambda: key in seen and seen[key] <= (45 if key == "túnel" else 100))
    check("túnel antes da reconexão", vpn)
    check("fim persistido", lambda: state()["fimUtc"] == initial["fimUtc"])
    check("offline após boot", lambda: not resolves("example.com"))
    log(sh("appops get " + pkg + " ACTIVATE_VPN"))
    log(sh("dumpsys activity broadcasts | grep -i foco | tail -20"))
    (out / "boot.txt").write_text(logs())
    boot_snapshot("antes-reconexao")
    photo("apos-boot")


def offline(reboot=True, panel=False):
    prepare()
    sh("cmd connectivity airplane-mode enable")
    sh("svc wifi disable; svc data disable")
    wait(lambda: sh("settings get global airplane_mode_on") == "1")
    log(sh("ip -4 route show table all"))
    wait(lambda: not sh("ip -4 route show table all | grep -E '^default .*dev (wlan|rmnet|eth)'"))
    assert not resolves("example.com")
    if panel:
        prepare_list()
        confirmed = start_panel()
    else:
        sh(f"am start -W -n {main} --ei sessao_min 4 --es bloquear_extra instagram.com --es bloquear_pacote br.foco.alvo")
    wait(vpn)
    initial = state()
    assert initial["iniciadaSemRede"] and initial["duracaoSegundos"] == (180 if panel else 240)
    log("início sem rede")
    photo("offline-inicio")
    log("fim salvo=" + initial["fimUtc"])
    failures = []
    end = dt.datetime.fromisoformat(initial["fimUtc"].replace("Z", "+00:00")).timestamp()

    def check(label, predicate, seconds=0):
        try:
            wait(predicate, seconds)
            log("OK: " + label)
        except (TimeoutError, ValueError, KeyError, subprocess.SubprocessError) as error:
            failures.append(label)
            log(f"FALHA: {label}: {error}")

    if panel:
        check("fim confirmado salvo", lambda: sh(f"date -d @{int(end)} +%H:%M") == confirmed)
        sh("input keyevent HOME")
        sh("am start -W -n " + main)
        check("contagem no painel", lambda: any(re.fullmatch(r"00:0[012]:[0-5]\d", n.get("text", "")) for n in nodes()), 12)
        photo("painel-contagem")
    if reboot:
        if sys.argv[2] == "offline30":
            # Controle em outro AVD, sem alterar o reboot imediato ou os prazos.
            boot_snapshot("inicio-controle")
            log("controle: aguardar 30 s na primeira sessão offline")
            time.sleep(30)
            assert vpn() and not resolves("example.com")
            assert state()["fimUtc"] == initial["fimUtc"]
            photo("controle-antes-boot")
        observe_boot(initial, check)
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
    def during(label, predicate, seconds):
        remaining = end - int(sh("date +%s"))
        check(label, lambda: int(sh("date +%s")) < end and predicate(), min(seconds, remaining))

    def selective(transport, seconds):
        during(transport + " permitido", lambda: resolves("example.com"), seconds)
        during(transport + " túnel", vpn, 0)
        during(transport + " bloqueado", lambda: "unknown host" in sh("ping -c 1 -W 2 instagram.com 2>&1"), 0)

    during("LTE", mobile, 45)
    selective("LTE", 35)
    sh("svc wifi enable")
    during("Wi-Fi", lambda: "wlan0" in sh("ip -4 route show table all | grep -E '^default .*dev (wlan|rmnet|eth)'"), 35)
    sh("svc data disable")
    selective("Wi-Fi", 30)

    def synced():
        current = state()
        if current["iniciadaSemRede"]:
            return False
        log("fim após ressincronização=" + current["fimUtc"])
        return current["duracaoSegundos"] == initial["duracaoSegundos"]

    during("hora ressincronizada e duração", synced, 65)
    # A ausência inicial do túnel não prova expiração. Usar o fim original.
    wait(lambda: int(sh("date +%s")) >= end - 5 or not vpn(), 255)
    check("sem encerramento antecipado", lambda: int(sh("date +%s")) >= end - 5)
    wait(lambda: int(sh("date +%s")) >= end, 255)
    check("túnel encerrado no prazo", lambda: not vpn() and int(sh("date +%s")) <= end + 30, 30)
    log("observação de R4 no AVD=" + sh("date -u"))
    for domain in ("instagram.com", "example.com"):
        check("R4 DNS " + domain, lambda: resolves(domain), 10)
    sh("am start -W -n br.foco.alvo/.AlvoActivity")
    time.sleep(3)
    check("R4 alvo livre", lambda: "br.foco.alvo/" in sh("dumpsys activity activities | grep topResumedActivity"))
    photo("rede-livre")
    if reboot:
        boot_snapshot("fim")
    for _ in range(3):
        time.sleep(5)
        check("R4 sem túnel tardio", lambda: not vpn())
    assert not failures, failures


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


def prepare_list():
    # Cada AVD recebe a própria lista e a Acessibilidade de teste.
    fixture = {"grupos": [{"id": "agenda", "nome": "Agenda", "ativo": True,
                           "dominios": ["instagram.com"], "pacotesAndroid": ["br.foco.alvo"]}]}
    adb("shell", "run-as " + pkg + " mkdir -p files")
    adb("shell", f"echo '{json.dumps(fixture)}' | run-as {pkg} tee files/lista.json")
    assert json.loads(sh("run-as " + pkg + " cat files/lista.json")) == fixture
    sh("settings put secure enabled_accessibility_services " + component + "FocoAcessibilidade")
    sh("settings put secure accessibility_enabled 1")
    time.sleep(3)


def open_panel():
    sh("am start -W -n " + main)
    click("VPN: verificar se necessário")
    click("Continuar para VPN")
    sh("input swipe 340 350 340 1100 350")


def start_panel():
    open_panel()
    click("3 min")
    wait(lambda: int(sh("date +%s")) % 60 < 45)
    click("Revisar sessão")
    texts = [n.get("text", "") for n in nodes()]
    photo("painel-confirmacao")
    assert any(t.startswith("Horário estimado pelo relógio do aparelho") for t in texts)
    assert "Sem proteção adicional contra desinstalação." in texts
    match = re.search(r"Não será possível parar até (\d\d:\d\d)", " ".join(texts))
    assert match and not vpn()
    log("painel offline, término apresentado=" + match[1])
    click("Confirmar")
    return match[1]


def panel_notices():
    prepare()
    prepare_list()
    open_panel()
    labels = set()
    for i in range(5):
        view = nodes()
        labels.update(n.get("text", "") for n in view)
        (out / f"avisos-{i}.xml").write_text(sh("cat /data/local/tmp/ui.xml"))
        photo(f"avisos-{i}")
        # O texto de bateria pode ficar abaixo da dobra mesmo com o status já visível.
        if any(x.startswith("Configurações restritas:") for x in labels) and any(
                x.startswith("Se o Android impedir a ativação") for x in labels):
            break
        sh("input swipe 350 1020 350 500 350")
    log(str(sorted(labels)))
    assert "Acessibilidade: concluído" in labels
    assert "Administrador do dispositivo: pendente" in labels
    assert "Isenção de bateria: pendente" in labels
    assert "O administrador adiciona proteção contra desinstalação no dispositivo." in labels
    assert "A isenção de bateria ajuda o Android a manter o serviço em segundo plano." in labels
    for _ in range(4):
        sh("input swipe 350 350 350 1120 350")
    click("1 min")
    click("Revisar sessão")
    dialog = [n.get("text") for n in nodes()]
    photo("avisos-confirmacao")
    assert "Sem proteção adicional contra desinstalação." in dialog
    assert "O Android pode limitar o serviço em segundo plano." in dialog
    click("Cancelar")
    assert not vpn()
    assert "Configurações restritas: concluído" not in labels, "Acessibilidade não comprova permissão restrita"
    assert "Configurações restritas: verificar se necessário" in labels
    assert any(x.startswith("Se o Android impedir a ativação") for x in labels)


def unreadable_schedule():
    prepare()
    adb("shell", f"run-as {pkg} mkdir -p files")
    adb("shell", f"echo '{{' | run-as {pkg} tee files/agenda.json")
    prepare_list()
    open_panel()
    click("3 min")
    click("Revisar sessão")
    view = nodes()
    photo("prazo-indisponivel")
    assert any("Não foi possível ler os horários" in n.get("text", "") for n in view)
    tree = ET.fromstring(sh("cat /data/local/tmp/ui.xml"))
    (out / "prazo.xml").write_text(ET.tostring(tree, encoding="unicode"))
    labels = [n for n in tree.iter("node") if n.get("text") == "Confirmar"]
    assert len(labels) == 1
    parents = {child: n for n in tree.iter() for child in n}
    button = labels[0]
    while button.get("class") != "android.widget.Button" and button.get("clickable") != "true":
        button = parents[button]
    assert button.get("enabled") == "false"
    tap(button)
    assert not vpn() and sh(f"run-as {pkg} cat files/agenda.json") == "{"
    assert sh("run-as " + pkg + " sh -c '[ ! -e files/sessao.json ] && echo ausente'") == "ausente"
    log("agenda ilegível preservada; confirmação desativada e sem sessão após toque")


def reopen_panel():
    prepare()
    prepare_list()
    open_panel()
    click("3 min")
    wait(lambda: int(sh("date +%s")) % 60 < 45)
    click("Revisar sessão")
    match = re.search(r"Não será possível parar até (\d\d:\d\d)", " ".join(n.get("text", "") for n in nodes()))
    assert match and not vpn()
    photo("01-confirmar")
    click("Confirmar")
    wait(vpn)
    original = state()
    end = dt.datetime.fromisoformat(original["fimUtc"].replace("Z", "+00:00")).timestamp()
    assert original["duracaoSegundos"] == 180 and sh(f"date -d @{int(end)} +%H:%M") == match[1]
    def countdown():
        for n in nodes():
            value = n.get("text", "")
            if re.fullmatch(r"00:0[012]:[0-5]\d", value):
                return int(value[3:5]) * 60 + int(value[6:])
        return 0
    wait(countdown)
    before = countdown()
    old = sh("pidof " + pkg)
    assert old and before > 0
    photo("02-antes")
    adb("shell", "am force-stop " + pkg)
    wait(lambda: not sh("pidof " + pkg) and not vpn())
    time.sleep(5)
    assert not sh("pidof " + pkg) and not vpn()
    log(f"PID {old} encerrado; sem processo nem túnel antes da reabertura explícita")
    adb("shell", "am start -W -n " + main)
    wait(countdown)
    after = countdown()
    new = sh("pidof " + pkg)
    assert new and new != old and 0 < after < before
    assert state()["fimUtc"] == original["fimUtc"]
    assert abs(after - (end - int(sh("date +%s")))) <= 6
    log(f"novo PID {new}; contagem {before} -> {after}; mesmo fim {original['fimUtc']}")
    photo("03-reaberto")
    wait(lambda: int(sh("date +%s")) >= end, 195)
    wait(lambda: not vpn() and any(n.get("text") == "Revisar sessão" for n in nodes()))
    assert resolves("example.com") and resolves("instagram.com")
    photo("04-livre")
    log("prazo encerrado, painel e DNS livres")


def worker_time():
    lines = sh("logcat -d -v epoch -s FocoAgenda:I")
    matches = re.findall(r"^\s*(\d+\.\d+) .*Worker tentativa=0 resultado=OCIOSA", lines, re.M)
    return float(matches[-1]) if matches else None


def battery_ready():
    power = sh("dumpsys power")
    (out / "energia-inicial.txt").write_text(power)
    return all(field in power for field in ("mIsPowered=false", "mBatteryLevel=15",
                                             "mBootCompleted=true", "mSettingsLoaded=true"))


def saver_active():
    power = sh("dumpsys power")
    (out / "energia.txt").write_text(power)
    active = ("Battery Saver is currently: ON" in power and
              re.search(r"Battery saver state machine:\s+Enabled=true\s+full=true\b", power))
    if active:
        log("dumpsys power: Battery Saver ON, Enabled=true, full=true")
    return bool(active)


def retry_after_boot(original, end):
    # O processo novo não pode usar o cache anterior. Não disparar o Worker por shell.
    wait(lambda: "Agenda ilegível" in logs(), 60)
    assert not vpn()
    for attempt, limit in [(0, 1200), (1, 180)]:
        until = time.monotonic() + limit
        while f"Worker tentativa={attempt} resultado=REPETIR" not in logs():
            assert not vpn() and time.monotonic() < until, f"tentativa {attempt} ausente ou VPN indevida"
            time.sleep(5)
        log(f"falha de leitura: tentativa={attempt} resultado=REPETIR")
    assert int(sh("date +%s")) >= end and not vpn()
    assert sh(f"run-as {pkg} cat files/agenda.json") == "{"
    adb("shell", f"run-as {pkg} mv files/agenda.teste files/agenda.json")
    assert json.loads(sh(f"run-as {pkg} cat files/agenda.json")) == original
    wait(lambda: "Worker tentativa=2 resultado=OCIOSA" in logs(), 240)
    assert "resultado=SOLICITADA" not in logs()
    for _ in range(3):
        time.sleep(5)
        assert not vpn()
    assert resolves("example.com") and resolves("instagram.com")
    log("tentativa=2 OCIOSA após restauração fora da janela; DNS livre")
    sh("am start -W -n br.foco.alvo/.AlvoActivity")
    time.sleep(3)
    assert "br.foco.alvo/" in sh("dumpsys activity activities | grep topResumedActivity")
    photo("releitura-livre")


def alarm(economy=False, retry=False):
    prepare()
    sh("appops set " + pkg + " SCHEDULE_EXACT_ALARM allow")
    prepare_list()
    open_panel()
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
    wait(worker_time, 60)
    first = worker_time()
    log(f"Worker inicial epoch={first}")
    (out / "antes-boot.txt").write_text(logs())
    assert not vpn()
    if retry:
        original = json.loads(sh(f"run-as {pkg} cat files/agenda.json"))
        assert original["regras"]
        adb("shell", f"run-as {pkg} mv files/agenda.json files/agenda.teste")
        adb("shell", f"echo '{{' | run-as {pkg} tee files/agenda.json")
    boot()
    wait(lambda: "evento=android.intent.action.BOOT_COMPLETED" in logs(), 45)
    assert not vpn()
    log("reboot antes da janela")
    if retry:
        return retry_after_boot(original, end)
    if economy:
        adb("shell", "dumpsys battery unplug")
        adb("shell", "dumpsys battery set level 15")
        wait(battery_ready)
        log("cmd power set-mode 1: " + adb("shell", "cmd power set-mode 1").decode().strip())
        wait(saver_active)
        log("economia de bateria confirmada antes da janela")
        photo("economia")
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
    selective = resolves("example.com") and not resolves("instagram.com")
    log(f"DNS seletivo durante janela={selective}")
    if economy:
        assert saver_active()
    wait(lambda: not vpn(), 330)
    assert end - 5 <= int(sh("date +%s")) <= end + 30
    wait(lambda: logs().count("evento=alarme") >= 2)
    assert resolves("example.com") and resolves("instagram.com")
    log("fim natural e R4")
    sh("am start -W -n br.foco.alvo/.AlvoActivity")
    time.sleep(3)
    assert "br.foco.alvo/" in sh("dumpsys activity activities | grep topResumedActivity")
    photo("agenda-livre")
    if economy:
        assert saver_active()
        log("economia confirmada após liberação; observar Worker sem forçar execução")
    # Não disparar o trabalho por comando. Aguardar o agendamento real após o boot.
    due = first + 900
    try:
        while True:
            second = worker_time()
            if second and second >= due:
                log(f"Worker OCIOSA epoch={second} intervalo={second-first:.3f}s atraso={second-due:.3f}s")
                break
            assert not vpn(), "túnel fora da janela"
            if int(sh("date +%s")) > due + 300:
                raise TimeoutError("ciclo periódico não observado em 15 min + 5 min de tolerância")
            time.sleep(5)
    finally:
        (out / "worker.txt").write_text(sh("dumpsys jobscheduler | grep -i -C 3 br.foco.bloqueador.dev"))
    time.sleep(5)
    assert not vpn() and resolves("instagram.com")
    if economy:
        assert saver_active()
    assert selective
    assert blocked


def vpn_dialog(name, accept):
    labels = ("OK", "Allow", "Permitir") if accept else ("Cancel", "Cancelar")

    def button():
        return next((n for n in nodes() if n.get("package") == "com.android.vpndialogs"
                     and n.get("enabled") == "true" and n.get("text") in labels), None)

    wait(lambda: button() is not None)
    photo(name)
    target = button()
    assert target is not None, "diálogo oficial desapareceu antes da decisão"
    tap(target)
    log(f"{name}: {target.get('text')}")


def exchange():
    # AVD próprio, sem appops de VPN pré-concedido e sem a Acessibilidade do Foco.
    def other():
        return "192.0.2.2/" in sh("ip -4 addr show")

    def allowed():
        return "ACTIVATE_VPN: allow" in sh("appops get " + pkg + " ACTIVATE_VPN")

    assert not allowed() and not vpn() and not other()
    sh("pm grant " + pkg + " android.permission.POST_NOTIFICATIONS")
    sh("am start -W -n br.foco.alvo/.ConsentimentoAlvo")
    vpn_dialog("01-ativar-alvo", True)
    wait(other)
    log("VPN do alvo ativa sem rotas")
    sh("am start -W -n " + main)
    click("VPN: verificar se necessário")
    for accept in (False, True):
        if accept:
            click("VPN: pendente")
        wait(lambda: any("substituir uma VPN" in n.get("text", "") for n in nodes()))
        assert other() and not vpn()
        photo("04-aviso" if accept else "02-aviso")
        click("Continuar para VPN")
        vpn_dialog("05-aceitar" if accept else "03-recusar", accept)
        if not accept:
            wait(lambda: any(n.get("text") == "VPN: pendente" for n in nodes()))
            assert other() and not vpn() and not allowed()
            assert sh("run-as " + pkg + " sh -c '[ ! -e files/sessao.json ] && echo ausente'") == "ausente"
            log("recusa manteve a outra VPN e não iniciou sessão")
    wait(lambda: allowed() and not other())
    assert not vpn(), "autorizar não equivale a iniciar sessão"
    log("troca autorizada pelo sistema; sessão ainda não iniciada")
    # A tela já está no topo. Sem SINGLE_TOP, am start pode só trazer a tarefa
    # existente à frente, sem entregar os extras a onNewIntent.
    start = sh(f"am start -W --activity-single-top -n {main} --ei sessao_min 1 --es bloquear_extra instagram.com 2>&1")
    log(start)
    assert "Status: ok" in start
    wait(lambda: vpn() and "iniciar(1 min): aceita=true" in logs())
    assert not other() and state()["duracaoSegundos"] == 60
    wait(lambda: resolves("example.com"))
    assert "unknown host" in sh("ping -c 1 -W 2 instagram.com 2>&1")
    log("Foco ativo com DNS seletivo")
    photo("06-foco-ativo")
    wait(lambda: not vpn(), 85)
    end = dt.datetime.fromisoformat(state()["fimUtc"].replace("Z", "+00:00")).timestamp()
    assert end - 5 <= int(sh("date +%s")) <= end + 30
    assert resolves("instagram.com") and resolves("example.com")
    for _ in range(3):
        time.sleep(5)
        assert not vpn() and not other()
    photo("07-fim")
    log("R4: DNS livre e três amostras sem reabertura em 15 s")


def browsers():
    from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
    from threading import Thread
    chrome = "com.android.chrome"
    packages = adb("shell", "pm list packages").decode().splitlines()
    assert "package:android" in packages
    inventory = {}
    for name in ("com.sec.android.app.sbrowser", "org.mozilla.firefox", "com.microsoft.emmx",
                 "com.brave.browser", chrome):
        version = None
        if "package:" + name in packages:
            match = re.search(r"versionName=(\S+)", sh("dumpsys package " + name))
            assert match, name
            version = match[1]
        inventory[name] = version
        log(f"{name}: {version or 'ausente'}")
    (out / "navegadores.json").write_text(json.dumps(inventory, indent=2))
    assert inventory[chrome]
    prepare()
    prepare_list()
    adb("shell", "pm grant com.android.chrome android.permission.POST_NOTIFICATIONS")
    page = b'<meta name="viewport" content="width=device-width"><h1>Foco A04</h1>' + b'<p>Controle livre</p>' * 150
    redirects = []

    class Page(BaseHTTPRequestHandler):
        def do_GET(self):
            if self.path == "/destino":
                self.send_response(302)
                self.send_header("Location", "https://instagram.com/")
                self.send_header("Cache-Control", "no-store")
                self.end_headers()
                redirects.append(time.monotonic())
                return
            self.send_response(200)
            self.send_header("Content-Type", "text/html")
            self.end_headers()
            self.wfile.write(page)

    def visit(path):
        adb("shell", f"am start -W -a android.intent.action.VIEW -d 'http://127.0.0.1:8765/{path}' -p {chrome}")

    def visible():
        return any(n.get("resource-id") == chrome + ":id/url_bar" and "127.0.0.1" in n.get("text", "") for n in nodes())

    with ThreadingHTTPServer(("127.0.0.1", 0), Page) as server:
        Thread(target=server.serve_forever, daemon=True).start()
        adb("reverse", "tcp:8765", f"tcp:{server.server_port}")
        try:
            visit("livre?q=instagram.com")
            for _ in range(8):
                view = nodes()
                if any(n.get("text") == "Foco A04" for n in view):
                    break
                for n in view:
                    if n.get("text") in ("Stay signed out", "Use without an account", "No thanks", "No, thanks", "Not now", "Skip", "Got it"):
                        log("Chrome sem conta: " + n.get("text", ""))
                        tap(n)
                        break
            wait(visible)
            wait(lambda: any(n.get("text") == "Foco A04" for n in nodes()))
            photo("01-origem")
            adb("shell", f"am start -W -n {main} --ei sessao_min 2")
            wait(vpn)
            visit("livre?q=instagram.com")
            wait(visible)
            assert any(n.get("text") == "Foco A04" for n in nodes()) and vpn()
            photo("02-livre")
            sh("input swipe 360 1080 360 230 350")
            time.sleep(1)
            photo("03-rolagem")
            log(f"barra identificável após rolar={visible()}")
            assert chrome + "/" in sh("dumpsys activity activities | grep topResumedActivity")
            assert not redirects
            visit("destino")
            wait(lambda: bool(redirects))
            log("origem local respondeu 302 para instagram.com")
            wait(lambda: any(n.get("package") == pkg and n.get("text", "").startswith("Bloqueado até") for n in nodes()))
            assert vpn()
            photo("04-bloqueio")
            wait(lambda: not vpn(), 145)
            assert resolves("example.com") and resolves("instagram.com")
            previous = len(redirects)
            visit("destino")
            wait(lambda: len(redirects) > previous)
            wait(lambda: any(n.get("resource-id") == chrome + ":id/url_bar" and "instagram.com" in n.get("text", "") for n in nodes()))
            time.sleep(4)
            assert chrome + "/" in sh("dumpsys activity activities | grep topResumedActivity") and not vpn()
            photo("05-livre-apos-fim")
            log("mesmo 302 após fim: Chrome em primeiro plano com endereço de destino")
            # Observar a configuração do próprio navegador, sem trocar provedor nem ligar DNS.
            sh("input keyevent KEYCODE_MENU")
            for _ in range(4):
                settings = next((n for n in nodes() if n.get("text") == "Settings"), None)
                if settings is not None:
                    break
                sh("input swipe 550 1050 550 390 400")
            if settings is not None:
                tap(settings)
                for label in ("Privacy and security", "Use secure DNS"):
                    for _ in range(4):
                        option = next((n for n in nodes() if n.get("text") == label), None)
                        if option is not None:
                            tap(option)
                            break
                        sh("input swipe 350 1000 350 400 300")
                    if option is None:
                        log("opção não localizada: " + label)
                        break
                else:
                    photo("06-dns-chrome")
                    log("tela de DNS do Chrome aberta, sem alterar a configuração")
                visit("livre")
                wait(visible)
            else:
                sh("input keyevent BACK")
                log("Settings ausente no menu")
            adb("shell", f"am start -W --activity-single-top -n {main} --ei sessao_min 1")
            wait(vpn)
            visit("livre")
            wait(visible)
            # Perfil descartável, sem login. Verificar apenas a Activity em primeiro plano
            # e o pedido da origem local, sem capturar a tela ou árvore da guia privada.
            sh("input keyevent KEYCODE_MENU")
            sh("input swipe 550 380 550 1050 350")
            private = next((n for n in nodes() if n.get("text") == "New Incognito tab"), None)
            if private is not None:
                try:
                    tap(private)
                    time.sleep(2)
                    log("opção privada acionada; prova sem capturas da guia")
                    sh("input keycombination 113 40")
                    time.sleep(1)
                    previous = len(redirects)
                    sh("input text http://127.0.0.1:8765/destino; input keyevent ENTER")
                    time.sleep(6)
                    top = sh("dumpsys activity activities | grep topResumedActivity")
                    log(f"302 após opção privada={len(redirects) > previous}; VPN={vpn()}; "
                        f"Chrome em primeiro plano={chrome + '/' in top}; bloqueio={'BloqueioActivity' in top}")
                    private_ok = len(redirects) > previous and vpn() and 'BloqueioActivity' in top
                finally:
                    sh("am force-stop com.android.chrome")
            else:
                log("opção privada não identificada no menu")
                private_ok = False
            wait(lambda: not vpn(), 85)
            assert resolves("example.com") and resolves("instagram.com")
            log("DNS livre no fim da segunda sessão")
            assert private_ok, "sem prova de 302 e bloqueio após selecionar guia privada"
        finally:
            adb("reverse", "--remove", "tcp:8765")
            server.shutdown()


def brave_control(browser):
    # Prova adicional, nunca substitui o erro da página externa.
    from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
    from threading import Thread

    class Page(BaseHTTPRequestHandler):
        def do_GET(self):
            self.send_response(200)
            self.send_header("Content-Type", "text/html")
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            self.wfile.write(b'<meta name="viewport" content="width=device-width"><h1>Foco A04</h1>')

    def visit(url):
        adb("shell", f"am start -W -a android.intent.action.VIEW -d {url} -p {browser}")

    def livre():
        return any(n.get("package") == browser and n.get("text") == "Foco A04" for n in nodes())

    with ThreadingHTTPServer(("127.0.0.1", 0), Page) as server:
        Thread(target=server.serve_forever, daemon=True).start()
        adb("reverse", "tcp:8765", f"tcp:{server.server_port}")
        try:
            visit("http://127.0.0.1:8765/antes")
            wait(livre)
            assert not vpn()
            photo("controle-01")
            adb("shell", f"am start -W -n {main} --ei sessao_min 1")
            wait(vpn)
            visit("http://127.0.0.1:8765/durante")
            wait(livre)
            assert vpn() and resolves("example.com")
            photo("controle-02")
            visit("https://instagram.com/")
            wait(lambda: any(n.get("package") == pkg and n.get("text", "").startswith("Bloqueado até") for n in nodes()))
            assert vpn()
            photo("controle-03")
            wait(lambda: not vpn(), 85)
            assert resolves("instagram.com") and resolves("example.com")
            visit("https://instagram.com/")
            wait(lambda: any(n.get("resource-id") == browser + ":id/url_bar" and "instagram.com" in n.get("text", "") for n in nodes()))
            time.sleep(4)
            photo("controle-04")
            assert browser + "/" in sh("dumpsys activity activities | grep topResumedActivity") and not vpn()
            log("Brave: controle local, tela Foco e retorno confirmados; falha externa mantida")
        finally:
            adb("reverse", "--remove", "tcp:8765")
            server.shutdown()


def external_browser():
    browser = {"samsung": "com.sec.android.app.sbrowser", "firefox": "org.mozilla.firefox",
               "edge": "com.microsoft.emmx", "brave": "com.brave.browser"}[sys.argv[2]]
    def visit(domain):
        log(sh(f"am start -W -a android.intent.action.VIEW -d https://{domain}/ -p {browser}"))

    def foreground():
        return browser + "/" in sh("dumpsys activity activities | grep topResumedActivity")

    controle_brave = sys.argv[3:4] == ["brave-corpo"]

    def rendered():
        if controle_brave:
            from brave_pagina import pagina_brave
            return foreground() and pagina_brave(nodes())
        return foreground() and any(n.get("text") == "Example Domain" for n in nodes())

    prepare()
    prepare_list()
    visit("example.com")
    for i in range(10):
        if rendered():
            break
        view = nodes()
        photo(f"config-{i}")
        log(str([n.get("text") for n in view if n.get("text")])[:500])
        options = ["Cancel", "Skip", "Skip intro", "Not now", "No thanks", "Maybe later", "Continue without an account",
                   "Stay signed out", "Don't allow", "Start browsing", "Got it", "Continue", "Next"]
        option = next((n for label in options for n in view if n.get("text") == label), None)
        if option is not None:
            tap(option)
        elif i in (3, 7):
            visit("example.com")
    try:
        wait(rendered)
    except TimeoutError:
        if browser == "com.brave.browser" and not controle_brave:
            photo("falha-externa")
            brave_control(browser)
        raise
    photo("01-livre")
    adb("shell", f"am start -W -n {main} --ei sessao_min 1")
    wait(vpn)
    visit("example.com")
    wait(rendered)
    assert vpn()
    photo("02-livre-durante")
    if browser == "org.mozilla.firefox":
        # Metadados do caminho até a barra, sem texto de página ou histórico.
        raw = sh("uiautomator dump /data/local/tmp/ui.xml >/dev/null && cat /data/local/tmp/ui.xml")
        if raw.startswith("<"):
            root = ET.fromstring(raw)
            parents = {child: parent for parent in root.iter() for child in parent}
            for bar in root.iter("node"):
                if bar.get("resource-id") != "ADDRESSBAR_URL_BOX" or bar.get("package") != browser:
                    continue
                desc = bar.get("content-desc", "")
                log("formato da barra de controle=" + repr(re.sub(r"(?:https?://)?example[.]com/?", "<host>", desc)[:95]))
                path = []
                while bar in parents:
                    path.append((bar.get("resource-id"), bar.get("class"), bar.get("index")))
                    bar = parents[bar]
                log(f"caminho da barra={path}")
    log(str([(n.get("resource-id"), n.get("class")) for n in nodes() if 'example.com' in n.get('text', '')]))
    visit("instagram.com")
    try:
        wait(lambda: any(n.get("package") == pkg and n.get("text", "").startswith("Bloqueado até") for n in nodes()))
        blocked = vpn()
    except TimeoutError:
        blocked = False
        log(str([(n.get("resource-id"), n.get("class")) for n in nodes() if 'instagram.com' in n.get('text', '')]))
        log(str([(n.get('resource-id'), n.get('class'), n.get('bounds')) for n in nodes()
                 if n.get('package') == browser and 'instagram.com' in n.get('content-desc', '')]))
    photo("03-durante")
    log(f"tela de bloqueio durante sessão={blocked}")
    wait(lambda: not vpn(), 85)
    assert resolves("example.com") and resolves("instagram.com")
    visit("instagram.com")
    time.sleep(3)
    photo("04-retorno")
    log(f"retorno: primeiro plano={foreground()} VPN={vpn()}")
    if browser == "org.mozilla.firefox":
        log("destino confirmado na tag após expiração=" + str(any(
            n.get("package") == browser and n.get("resource-id") == "ADDRESSBAR_URL_BOX"
            and "instagram.com" in n.get("content-desc", "") for n in nodes())))
    try:
        wait(lambda: foreground() and any("instagram.com" in n.get("text", "") and n.get("resource-id", "").startswith(browser + ":id/") for n in nodes()))
    except TimeoutError:
        if browser == "org.mozilla.firefox" and foreground() and not vpn():
            view = nodes()
            retry = next((n for n in view if n.get("package") == browser and n.get("text") == "Try Again"), None)
            if retry is not None and any(n.get("text") == "Address Not Found" for n in view):
                tap(retry)
                time.sleep(8)
                photo("05-repetir")
                log(f"Firefox após Try Again: primeiro plano={foreground()} VPN={vpn()}")
        raise
    time.sleep(4)
    photo("04-apos")
    assert foreground() and not vpn()
    log("DNS livre e navegador em primeiro plano após expiração")
    assert blocked


scenario = {**dict.fromkeys(("samsung", "firefox", "edge", "brave"), external_browser),
            "offline30": offline,
            "navegadores": browsers, "troca": exchange, "offline": offline, "rede": lambda: offline(False), "agenda": alarm,
            "avisos": panel_notices, "reabrir": reopen_panel,
            "prazo": unreadable_schedule,
            "economia": lambda: alarm(True),
            "releitura": lambda: alarm(retry=True),
            "painel": lambda: offline(False, panel=True)}[sys.argv[2]]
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
    if sys.argv[2] == "economia":
        sh("cmd power set-mode 0; dumpsys battery reset")
    (out / "eventos.txt").write_text(logs())
    (out / "rotas.txt").write_text(sh("ip route show table all"))

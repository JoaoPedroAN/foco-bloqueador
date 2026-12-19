"""Obtenção e verificação de navegadores apenas no AVD descartável de CI."""
import hashlib
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile

if os.getenv('GITHUB_ACTIONS') != 'true' or os.getenv('RUNNER_OS') != 'Linux':
    raise SystemExit('Exclusivo do Actions')


def run(*args):
    return subprocess.check_output(args, text=True, timeout=180).strip()


if not run('adb', 'get-serialno').startswith('emulator-') or run('adb', 'shell', 'getprop', 'ro.kernel.qemu') != '1':
    raise SystemExit('AVD obrigatório')

packages = {'samsung': 'com.sec.android.app.sbrowser', 'edge': 'com.microsoft.emmx',
            'firefox': 'org.mozilla.firefox', 'brave': 'com.brave.browser'}
name = sys.argv[1]
pkg = packages[name]
# Impressões públicas: privacyguides/verified-apps #9711, #5828.
pins = {'samsung': {'34df0e7a9f1cf1892e45c056b4973cd81ccf148a4050d11aea4ac5a65f900a42'},
        'edge': {'01e1999710a82c2749b4d50c445dc85d670b6136089d0a766a73827c82a1eac9',
                 'f6a17139956be7c7dd0e537710025dd21690ae805b20b619eed9d6678ac46b28'}}
urls = {'edge': ['https://pool.apk.aptoide.com/appupdater/com-microsoft-emmx-440205623-77892303-c3e079f23305ffae6d4acfa37eaa9004.apk'],
        'samsung': ['https://pool.apk.aptoide.com/appupdater/com-sec-android-app-sbrowser-1310081502-77605750-bd05f275ccfe00d2a57db08195793541.apk'],
        'brave': ['https://github.com/brave/brave-browser/releases/download/v1.101.67/BraveMonox64.apk'],
        'firefox': ['https://archive.mozilla.org/pub/fenix/releases/162.0.1/android/fenix-162.0.1-android-x86_64/fenix-162.0.1.multi.android-x86_64.apk']}
urls['edge'] += ['https://pool.apk.aptoide.com/appupdater/com-microsoft-emmx-434105323-77606320-f3528377693499b3bd5c412ad824d489.apk', 'https://pool.apk.aptoide.com/appupdater/com-microsoft-emmx-371911505-77904998-085661a3bceb47933125e80d80de3f4f.apk']
urls['samsung'] += ['https://pool.apk.aptoide.com/appupdater/com-sec-android-app-sbrowser-1300527502-77939645-61f2c75ff8f76760a3bab0d090a99ff8.apk', 'https://pool.apk.aptoide.com/appupdater/com-sec-android-app-sbrowser-1280509502-73055332-a55bf9b25537b71364f2950b9a151775.apk']
tools = Path(run('bash', '-c', 'find "$ANDROID_HOME/build-tools" -name apksigner | sort -V | tail -1')).parent
print(pkg, run('adb', 'shell', 'getprop', 'ro.product.cpu.abilist'), flush=True)


def verify(apk):
    cert = run(tools / 'apksigner', 'verify', '--print-certs', apk)
    # O Source Stamp da loja não é assinatura do pacote.
    keys = sorted(set(re.findall(r'^(?:V[0-9.]+ Signer:|Signer #\d+) certificate SHA-256 digest: ([0-9a-f]{64})$', cert, re.M)))
    if len(keys) != 1 or (name in pins and keys[0] not in pins[name]):
        raise ValueError(f'certificado não reconhecido: {keys}')
    info = run(tools / 'aapt', 'dump', 'badging', apk).splitlines()[0]
    if not info.startswith(f"package: name='{pkg}'"):
        raise ValueError('pacote inesperado')
    print(info[:180], keys, flush=True)
    return tuple(keys)


def install(tmp, url):
    file = tmp / 'original.apk'
    print(url, flush=True)
    run('curl', '--proto', '=https', '--proto-redir', '=https', '-fsSL', '--max-time', '145',
        '--max-filesize', '650000000', '-o', file, url)
    with file.open('rb') as stream:
        sha = hashlib.file_digest(stream, 'sha256').hexdigest()
    print('SHA256', sha, flush=True)
    hashes = {
        "edge": [
            "146576a69fdfaefdcef7e3b7df37c7329549093774df2e782aac4fdeda794c2a",
            "e785486a7d2675352f1a631b73219ecb20d01ff113969b8d2bad3f0623dfe0de",
            "9f95df8705c12bfdfc5a119512d7086477205c8a0c71550155b1ed09305776b7",
        ],
        "samsung": [
            "7e0a2d9b02f6fc4f0d86aab894d6741a644cb17027415a2f94d4e8e6fba4e396",
            "b0196949a20e4e323995a2026bfaeb0ca29264517ab249bc84818bd491eb46c6",
            "7bae4fa2df93dd7631f5e80d38f62643f2d35b83ba525eab773645e0ba8a1a1f",
        ],
        "firefox": [
            "2a7e00a2707a011310eb1ceca8b8557b72d423ddeace27fc0f98b3086081d33a",
        ],
        "brave": [
            "5fa7aaea5dbd53a69ae97e4dadc3af57d7772deac3fec933a7d7d93c218a7bec",
        ],
    }
    if sha != hashes[name][urls[name].index(url)]:
        raise ValueError('digest divergente do APK registrado na CI')
    files = [file]
    with zipfile.ZipFile(file) as z:
        if 'AndroidManifest.xml' not in z.namelist():
            parts = [x for x in z.infolist() if x.filename.endswith('.apk')]
            if not parts or len(parts) > 100 or sum(x.file_size for x in parts) > 800000000:
                raise ValueError('bundle inesperado')
            files = []
            for i, part in enumerate(parts):
                target = tmp / f'{i}.apk'
                with z.open(part) as src, target.open('wb') as dst:
                    shutil.copyfileobj(src, dst)
                files.append(target)
    if len({verify(x) for x in files}) != 1:
        raise ValueError('assinaturas divergentes')
    print(run('adb', 'install' if len(files) == 1 else 'install-multiple', *files), flush=True)
    if 'package:' not in run('adb', 'shell', 'pm', 'path', pkg):
        raise RuntimeError('instalação não confirmada')


for url in urls[name]:
    try:
        with tempfile.TemporaryDirectory(dir=os.environ['RUNNER_TEMP']) as d:
            install(Path(d), url)
        break
    except (subprocess.SubprocessError, ValueError, zipfile.BadZipFile, RuntimeError) as exc:
        print(str(exc)[:300], flush=True)
else:
    raise SystemExit('nenhum APK verificado e instalado')

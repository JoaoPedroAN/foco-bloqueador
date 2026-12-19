"""Teste anônimo no runner. Não grava mídia, identificadores, títulos ou páginas."""
import asyncio
import json
import os
import re
import sys
from pathlib import Path

from playwright.async_api import async_playwright, Error

PDF = ("https://drive.google.com/viewerng/viewer?embedded=true&url="
       "npr.brightspotcdn.com/5a/69/5824db2a421e80b199abdd1cfa42/impact-report-2025-6-24-web.pdf")


async def documento(page, dados):
    def observar(r):
        if r.request.resource_type == "document" and r.url.startswith("https://drive.google.com/viewerng/"):
            dados["pdf_http"] = r.status

    page.on("response", observar)
    dados["pdf_interrupcoes"] = 0
    for tentativa in range(1, 4):
        dados["pdf_tentativa"] = tentativa
        try:
            await page.goto(PDF, wait_until="commit", timeout=6000)
        except Error as e:
            dados["pdf_interrupcoes"] += 1
            dados["pdf_navegacao"] = next((x for x in ("ERR_ABORTED", "ERR_FAILED", "ERR_NAME_NOT_RESOLVED")
                                           if x in str(e)), type(e).__name__)
        estavel = 0
        for _ in range(7):
            await asyncio.sleep(1)
            try:
                pagina = await page.evaluate("""() => [...document.querySelectorAll('img, canvas')].some(e=>{
                    const b=e.getBoundingClientRect();
                    return b.width>300 && b.height>300 && b.bottom>0 && b.top<innerHeight
                      && b.right>0 && b.left<innerWidth && getComputedStyle(e).visibility==='visible'
                      && (e.naturalWidth || e.width)>300 && (e.naturalHeight || e.height)>300
                      && (e.tagName==='CANVAS'||(e.complete && e.naturalWidth>0));
                })""")
            except Error:
                dados["pdf_interrupcoes"] += 1
                estavel = 0
                continue
            estavel = estavel+1 if pagina and dados.get("pdf_http")==200 and page.url.startswith(
                "https://drive.google.com/viewerng/") else 0
            if estavel >= 2:
                dados["pdf_renderizado"] = True
                return


async def pasta(page, url, dados):
    resposta = await page.goto(url, wait_until="domcontentloaded")
    dados["pasta_http"] = resposta.status
    await page.wait_for_timeout(5000)
    dados["login"] = page.url.startswith("https://accounts.google.com/")
    itens = page.locator("[data-id]:visible")
    dados["itens"] = await itens.count()
    if not resposta.ok or not page.url.startswith("https://drive.google.com/"):
        return
    alvo = itens.filter(has_text=re.compile(r"\.(mp4|webm|m4v|mov|avi|mkv)\b", re.I))
    if not await alvo.count():
        alvo = itens.filter(has=page.locator('[data-mime-type^="video/"],[aria-label*="Video" i]'))
    dados["videos"] = await alvo.count()
    if not dados["videos"]:
        return
    await alvo.first.dblclick(timeout=4000)
    for _ in range(18):
        for frame in page.frames:
            try:
                player = frame.locator("video").first
                if not await player.count():
                    botao = frame.locator(".ytp-large-play-button:visible").first
                    if await botao.count():
                        await botao.click(timeout=1000)
                    continue
                await player.evaluate("(v)=>{v.muted=true;v.play().catch(()=>{});}")
                await asyncio.sleep(2)
                amostra = "(v)=>[v.currentTime,v.getVideoPlaybackQuality().totalVideoFrames,v.ended]"
                t0, q0, _ = await player.evaluate(amostra)
                await asyncio.sleep(3)
                t1, q1, fim = await player.evaluate(amostra)
                dados["avanco_ms"] = round((t1-t0)*1000)
                dados["quadros"] = q1-q0
                if t1-t0 >= 1 and q1-q0 >= 5:
                    dados["reproduziu"] = True
                    return
                if fim:
                    return
            except Error:
                continue
        await asyncio.sleep(0.75)


async def candidato(fase, url=None):
    """Carrega a extensão instalada só em perfil novo do Edge descartável."""
    extensao = Path(os.environ["ProgramFiles"]) / "FocoBloqueador/extensoes/chromium"
    if url:
        extensao = Path(os.environ["GITHUB_WORKSPACE"]) / "extensao-chromium"
    perfil = Path(os.environ["RUNNER_TEMP"]) / ("edge-foco-" + fase)
    dados = {"fase": fase, "pdf_renderizado": False, "alvo_ok": False}
    async with async_playwright() as pw:
        ctx = await pw.chromium.launch_persistent_context(
            perfil, channel="msedge", headless=True, chromium_sandbox=True,
            ignore_default_args=["--disable-extensions"],
            args=["--headless=new", f"--load-extension={extensao}"])
        try:
            pagina, alvo = await ctx.new_page(), await ctx.new_page()
            if url:
                try:
                    await asyncio.wait_for(asyncio.gather(documento(pagina, dados),
                                                          pasta(await ctx.new_page(), url, dados)), 32)
                except Exception as erro:
                    dados["erro_controle"] = type(erro).__name__
            else:
                await documento(pagina, dados)
            dados["extensao"] = any(w.url.startswith("chrome-extension://kafpffbpnmjobbnnipbedpnacjomgeai/")
                                    for w in ctx.service_workers)
            try:
                destino = "https://www.youtube.com/watch?v=M7lc1UVf-VE" if url else "https://www.youtube.com/robots.txt"
                r = await alvo.goto(destino, timeout=7000 if url else 15000, wait_until="domcontentloaded")
                dados["alvo_http"] = r.status
                if not url:
                    dados["alvo_ok"] = fase != "durante" and r.status == 200 and "user-agent:" in (
                        await alvo.locator("body").inner_text()).lower()
            except Error as erro:
                dados["interceptado"] = "net::ERR_BLOCKED_BY_CLIENT" in str(erro)
                dados["alvo_ok"] = fase == "durante" and dados["interceptado"]
            if url and "alvo_http" in dados:
                dados["alvo_ok"] = fase != "durante" and dados["alvo_http"] == 200 and "youtube.com/watch" in alvo.url
                await alvo.evaluate("() => {const v=document.querySelector('video'); if(v){v.muted=true;v.play().catch(()=>{});}}")
                frames = "() => document.querySelector('video')?.getVideoPlaybackQuality().totalVideoFrames ?? 0"
                inicial = await alvo.evaluate(frames)
                await asyncio.sleep(3)
                dados["quadros_youtube"] = await alvo.evaluate(frames) - inicial
                dados["login_youtube"] = await alvo.evaluate("() => /sign in to confirm/i.test(document.body.innerText)")
                dados["player_youtube"] = await alvo.locator("video").count()
        finally:
            await ctx.close()
    print(json.dumps(dados, sort_keys=True))
    ok = dados["extensao"] and dados.get("alvo_ok") and dados["pdf_renderizado"]
    return 0 if ok and (not url or dados.get("reproduziu")) else 1


async def main():
    if os.getenv("RUNNER_ENVIRONMENT") != "github-hosted":
        raise SystemExit(2)
    if sys.argv[2:] == ["--candidato"] and sys.argv[1] in ("antes", "durante", "depois"):
        return await candidato(sys.argv[1])
    evento = json.loads(Path(os.environ["GITHUB_EVENT_PATH"]).read_text(encoding="utf8"))
    url = evento["inputs"]["pasta"]
    if not re.fullmatch(r"https://drive\.google\.com/drive/folders/[\w-]+", url):
        raise SystemExit(2)
    if sys.argv[2:] == ["--edge"]:
        return await candidato(sys.argv[1], url)
    dados = {"fase": sys.argv[1], "pdf_renderizado": False, "reproduziu": False}
    async with async_playwright() as pw:
        browser = await pw.chromium.launch(channel="chrome", headless=True)
        try:
            a, b = await browser.new_page(), await browser.new_page()
            async def medir(chave, trabalho):
                try:
                    await asyncio.wait_for(trabalho, 33)
                except Exception as erro:
                    dados[chave] = type(erro).__name__
            await asyncio.gather(medir("pdf_erro", documento(a, dados)), medir("pasta_erro", pasta(b, url, dados)))
        finally:
            await browser.close()
    print(json.dumps(dados, sort_keys=True))
    return 0 if dados["pdf_renderizado"] and dados["reproduziu"] else 1


if __name__ == "__main__":
    sys.exit(asyncio.run(main()))

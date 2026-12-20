"""Diagnóstico da barra no AVD; não comprova carregamento de conteúdo."""


def destino_firefox(nos):
    for no in nos:
        if no.get("package") != "org.mozilla.firefox" or no.get("resource-id") != "ADDRESSBAR_URL_BOX":
            continue
        valor = no.get("content-desc", "").strip().removesuffix(". Search or enter address")
        # A prova abre a raiz HTTPS; a barra pode ocultar o esquema e a barra final.
        if valor.lower().removeprefix("https://").removesuffix("/") in ("instagram.com", "www.instagram.com"):
            return True
    return False

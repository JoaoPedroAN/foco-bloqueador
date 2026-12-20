"""Diagnóstico da barra no AVD; não comprova carregamento de conteúdo."""


def destino_firefox(nos):
    return any(n.get("package") == "org.mozilla.firefox" and n.get("resource-id") == "ADDRESSBAR_URL_BOX"
               and "instagram.com" in n.get("content-desc", "") for n in nos)

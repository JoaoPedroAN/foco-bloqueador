"""Identificação da página pública de controle no Brave, somente no AVD."""


def pagina_brave(view):
    pacote = "com.brave.browser"
    origem = {"example.com", "example.com/", "https://example.com", "https://example.com/"}
    corpo = ("This domain is for use in documentation examples without needing permission. "
             "This is not a service; avoid relying on it for testing and monitoring purposes.")
    visiveis = [n for n in view if n.get("package") == pacote and n.get("visible-to-user") != "false"]
    return (any(n.get("resource-id") == pacote + ":id/url_bar" and n.get("text") in origem for n in visiveis)
            and any(n.get("text") == corpo for n in visiveis))

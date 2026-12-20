def pagina_brave(view):
    return any(n.get("text") == "Example Domain" for n in view)

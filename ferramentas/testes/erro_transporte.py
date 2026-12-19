def classificar(exc):
    codigo = getattr(exc, "winerror", None) or getattr(exc, "errno", None)
    if codigo == 10013 and isinstance(exc, OSError):
        return "PermissionError10013"
    return type(exc).__name__ + (str(codigo) if isinstance(codigo, int) else "")

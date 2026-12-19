def classificar(exc):
    if getattr(exc, "winerror", None) == 10013:
        return "PermissionError"
    return type(exc).__name__ + str(getattr(exc, "winerror", "") or "")

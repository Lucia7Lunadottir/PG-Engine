"""Старые сцены: компонент поменялся — переводим его значения на новый лад. Новый перевод = функция + строка в BY_COMPONENT."""


def _camera(old):
    """До 07.12.2026 у виртуальной камеры был один режим."""
    if "PositionControl" in old:
        return old
    damping = float(old.get("Damping", .3))
    new = {k: v for k, v in old.items() if k not in ("Damping", "TurnWithTarget", "LookHeight", "Shake")}
    new |= {"PositionDamping": [damping] * 3, "AimDamping": damping, "LookOffset": [0, float(old.get("LookHeight", .5)), 0],
            "Binding": "LockToTargetNoRoll" if old.get("TurnWithTarget") else "World"}
    if old.get("Shake"):
        new |= {"Noise": "Shake", "NoiseAmplitude": float(old["Shake"])}
    return new


BY_COMPONENT = {"VirtualCamera": _camera}


def upgrade(name, values):
    if name not in BY_COMPONENT or not isinstance(values, dict):
        return values
    try:
        return BY_COMPONENT[name](values)
    except (TypeError, ValueError):         # испорченные значения починит schema.fill
        return values

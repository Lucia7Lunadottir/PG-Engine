"""Старые сцены: компонент поменялся — переводим его значения на новый лад. Новый перевод = функция + строка в BY_COMPONENT."""


def _camera(old):
    """До 07.12.2026 у виртуальной камеры был один режим."""
    if "PositionControl" in old:
        return old
    damping = float(old.get("Damping", .3))
    new = {key: value for key, value in old.items() if key not in ("Damping", "TurnWithTarget", "LookHeight", "Shake")}
    new |= {"PositionDamping": [damping] * 3, "AimDamping": damping, "LookOffset": [0, float(old.get("LookHeight", .5)), 0],
            "Binding": "LockToTargetNoRoll" if old.get("TurnWithTarget") else "World"}
    if old.get("Shake"):
        new |= {"Noise": "Shake", "NoiseAmplitude": float(old["Shake"])}
    return new


def _light(old):
    """10.12.2026 Plasma и Clusters стали одним живым светом Realtime (её решение: «зачем вообще разделение?»)."""
    return {**old, "Mode": "Realtime"} if old.get("Mode") in ("Plasma", "Clusters") else old


def _sound(old):
    """Первый день звука: кривая называлась иначе и была слишком крутой."""
    return {**old, "Rolloff": "Smooth"} if old.get("Rolloff") == "Logarithmic" else old


def _particles(old):
    """До 08.12.2026 у частиц было два цвета и два размера вместо градиента и кривой."""
    if "Colors" in old or "StartColor" not in old:
        return old
    start = old["StartColor"]
    end = old.get("EndColor", "#ff330d")
    first = float(old.get("StartOpacity", 1))
    last = float(old.get("EndOpacity", .5))
    size = float(old.get("StartSize", .2))
    count = float(old.get("Count", 50)) if old.get("Emission") == "Burst" else float(old.get("Rate", 50)) * float(old.get("Lifetime", 2))
    gone = ("StartColor", "EndColor", "StartOpacity", "EndOpacity", "EndSize")
    return {**{key: value for key, value in old.items() if key not in gone}, "Simulation": "GPU" if count > 1000 else "CPU",
            "Colors": [[0.0, start, 0.0], [.08, start, first], [.85, end, last], [1.0, end, 0.0]],
            "SizeOverLife": [[0.0, 1.0], [1.0, round(float(old.get("EndSize", .05)) / size, 4) if size > 0 else 1.0]]}


def _trees(old):
    """16.12.2026 у леса стало несколько видов деревьев (Kinds: модель или префаб). Старая модель — первый вид;
    старое поле Model остаётся (скрыто): по нему движок находит её материалы по частям (Materials)."""
    if kinds := old.get("Kinds"):                    # строки 16.12 с отдельным Prefab — в одно поле Model
        if any(isinstance(kind, dict) and kind.get("Prefab") for kind in kinds):
            return {**old, "Kinds": [{**{key: value for key, value in kind.items() if key != "Prefab"}, "Model": kind.get("Prefab") or kind.get("Model", "")}
                                     if isinstance(kind, dict) else kind for kind in kinds]}
        return old
    if not old.get("Model"):
        return old
    return {**old, "Kinds": [{"Model": old["Model"], "Material": old.get("Material", ""), "Materials": old.get("Materials") or {}, "Weight": 1.0}]}


BY_COMPONENT = {"Trees": _trees, "LightProbes": _light, "ParticleSystem": _particles, "VirtualCamera": _camera, "AudioSource": _sound}


def upgrade(name, values):
    if name not in BY_COMPONENT or not isinstance(values, dict):
        return values
    try:
        return BY_COMPONENT[name](values)
    except (TypeError, ValueError):         # испорченные значения починит schema.fill
        return values


HEROES = ("ThirdPersonMovement", "FirstPersonMovement")


def split_hero(item):
    """До 08.12.2026 весь герой был одним компонентом; теперь он из частей, как в World without Time."""
    components = item["components"]
    for name in HEROES:
        old = components.get(name)
        if not isinstance(old, dict) or "WalkSpeed" not in old:
            continue
        try:
            parts = _hero_parts(name, old)
        except (TypeError, ValueError):
            parts = {name: {}}
        # части встают сразу за героем; что уже есть на объекте, не трогаем
        item["components"] = {}
        for key, values in components.items():
            item["components"] |= {part_key: part for part_key, part in parts.items() if part_key == name or part_key not in components} if key == name else {key: values}
        if isinstance(item.get("off"), list) and name in item["off"]:
            item["off"] = [*item["off"], *(part for part in parts if part not in components)]
        return


def _hero_parts(name, old):
    def number(key, default):
        return float(old.get(key, default))

    gravity = number("Gravity", 20)
    coyote = number("CoyoteTime", .15)
    wide = number("FieldOfView", 60)
    # прежняя высота прыжка: пока идёт CoyoteTime, тяжесть ещё не действует
    power = round((gravity * gravity * coyote * coyote + 2 * gravity * number("JumpHeight", 1.2)) ** .5 - gravity * coyote, 3)
    hero = {"MoveSpeed": number("WalkSpeed", 3), "RunSpeed": number("RunSpeed", 6)}
    if "TurnTime" in old and number("TurnTime", .1) != .1:          # 0.1 стояло само, его никто не выбирал
        hero["TurnSmoothTime"] = number("TurnTime", .1)
    if name == "FirstPersonMovement":
        hero |= {setting: old[setting] for setting in ("LookHeight", "LookSpeed", "MinPitch", "MaxPitch", "FieldOfView", "HideBody") if setting in old}
        hero.pop("TurnSmoothTime", None)
    parts = {name: hero,
             "CharacterController": {"SlopeLimit": number("MaxSlope", 50), "StepOffset": number("StepHeight", .35), "PushForce": number("PushForce", 300)},
             "GravityCharacter": {"Gravity": -gravity, "CoyoteTime": coyote},
             "JumpController": {"JumpPower": power, "UltraJumpPower": round(power * 2, 3)},
             "MovementCameraFOV": {"BaseFOV": wide, "WalkFOV": wide, "RunFOV": number("RunFieldOfView", 68)}}
    if number("DashTime", .2) > 0:
        parts["DashController"] = {"DashSpeed": number("DashSpeed", 12), "DashDuration": number("DashTime", .2), "DashCooldown": number("DashCooldown", 1)}
    return parts


# узлы графов, сменившие имя: старые файлы открываются с новым (её 12.12: «DoesImplement переименуй в DoesImplementInterface»)
RENAMED_NODES = {"DoesImplement": "DoesImplementInterface"}

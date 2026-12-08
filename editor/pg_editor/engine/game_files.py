"""Складывает собранную игру: движок, файлы игры, настройки. Идёт в стороне от окна."""
import json
from pathlib import Path
import shutil
import struct

from ..core import build_settings as settings

EXE, HOST = "PG.EditorHost", b"PG.EditorHost.dll"
ROOM = 1024                     # столько места под имя оставил сам .NET
USELESS = (".pdb", ".xml", ".dbg")
EXTRA = ("createdump", "libmscordbi.so", "libmscordaccore.so")      # только для отладки
WINDOW = 2                      # «программа с окном»: иначе Windows покажет чёрную консоль


def launcher(source, windows):
    """Программа, которую запускает игрок: она лежит снаружи, а движок — в папке Engine."""
    data = bytearray(Path(source).read_bytes())
    at = data.find(HOST + b"\0")
    name = (b"Engine\\" if windows else b"Engine/") + HOST
    if at < 0 or any(data[at + len(HOST):at + ROOM]):
        raise OSError("unknown launcher")
    data[at:at + len(name)] = name
    if windows:
        header = struct.unpack_from("<I", data, 0x3C)[0]
        struct.pack_into("<H", data, header + 24 + 68, WINDOW)
    return bytes(data)


def pack(player, project, values, start, code, out, tell):
    """player — упакованный движок; start — первое сообщение игре; out — пустая папка. tell(доля) — сколько готово."""
    windows = values["target"] == settings.WINDOWS
    out, project = Path(out), Path(project)
    engine = [p for p in sorted(Path(player).rglob("*")) if p.is_file() and not p.name.endswith(USELESS) and p.name not in EXTRA and p.stem != EXE or p.name.startswith(EXE + ".")]
    game = list(settings.files(project))
    sizes = sum(p.stat().st_size for p in (*engine, *game)) or 1
    done = 0
    for source, target in (*((p, out / "Engine" / p.relative_to(player)) for p in engine if p.suffix != ".exe"), *((p, out / "Data/Assets" / p.relative_to(project)) for p in game)):
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, target)
        done += source.stat().st_size
        tell(done / sizes)
    if code and Path(code).exists():
        shutil.copy2(code, out / "Engine/Game.dll")
    exe = out / (settings.safe_name(values["name"]) + (".exe" if windows else ""))
    exe.write_bytes(launcher(Path(player) / (EXE + (".exe" if windows else "")), windows))
    exe.chmod(0o755)
    (out / "Data/Assets").mkdir(parents=True, exist_ok=True)
    about = {k: values[k] for k in ("name", "width", "height", "fullscreen", "vsync")}
    (out / "Data/Game.json").write_text(json.dumps({**about, "scenes": [settings.scene_name(s) for s in values["scenes"]], "start": start}, ensure_ascii=False), encoding="utf-8")
    return exe


def licenses(source, out):
    """Чужие библиотеки: их авторы просят называть себя."""
    lines = [f"{name}\n  {v.get('license', '')}. {v.get('copyright') or v.get('authors', '')}\n  {v.get('url', '')}\n" for name, v in json.loads(Path(source).read_text(encoding="utf-8")).items()]
    (Path(out) / "Licenses.txt").write_text("\n".join(lines), encoding="utf-8")


def replace(ready, place):
    """Готовая сборка встаёт на место прошлой. Чужую папку не трогаем."""
    place = Path(place)
    if not settings.is_ours(place):
        raise OSError(str(place))
    place.parent.mkdir(parents=True, exist_ok=True)
    old = place.with_name(f".{place.name}.previous")
    if old.exists():
        shutil.rmtree(old)
    if place.exists():
        place.rename(old)
    Path(ready).rename(place)
    shutil.rmtree(old, ignore_errors=True)

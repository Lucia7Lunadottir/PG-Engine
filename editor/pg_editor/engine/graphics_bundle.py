"""Один движок игры на несколько графических API (её просьба 10.12: «не одна сборка, а несколько бекендов под лучший результат»).

Под каждый API движок собирается отдельно (game_build), и копии отличаются лишь несколькими файлами: у Stride на каждый API свои
Stride.Graphics, Stride.Games, Stride.Input, Stride.Video, Stride.VirtualReality. Здесь из этих копий складывается одна:
общее — в корне, отличающееся — в graphics/<API>/, порядок — в graphics/order.txt. Сам выбор делает движок
(GraphicsChoice.cs): берёт первый API из порядка, а не завёлся — перезапускает игру со следующим."""
import hashlib
import json
from pathlib import Path
import shutil

FOLDER = "graphics"
ORDER = "order.txt"
OWN = (".deps.json", ".runtimeconfig.json")             # описание программы у всех копий своё, но остаётся одно — главного API
# у копий разные, но остаются в корне от главного API: база ресурсов Stride (data/) отличается только именем файла, содержимое
# то же (проверено 10.12 на Direct3D 11 и Vulkan); главная сборка отличается только своими номерами, а подменить её нельзя —
# с неё программа начинается. Кода под один API в движке нет: какой API идёт, он спрашивает у Stride (ShaderCache.Graphics).
SHARED = ("data/",)


def _digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def _files(folder):
    return {path.relative_to(folder).as_posix(): path for path in folder.rglob("*") if path.is_file() and not path.name.endswith(OWN)}


def differing(players):
    """Какие файлы у копий разные (или есть не у всех). players — {API: папка}, первый — главный."""
    listed = {api: _files(Path(folder)) for api, folder in players.items()}
    names = set().union(*listed.values())
    result = set()
    for name in names:
        digests = {_digest(files[name]) if name in files else None for files in listed.values()}
        if len(digests) > 1:
            result.add(name)
    return result


def compose(players, out, entry):
    """Сложить копии в out. entry — имя главной сборки (PG.EditorHost.dll). Возвращает, что разложено по папкам API."""
    order, out = list(players), Path(out)
    moved = {name for name in differing(players) if name != entry and not name.startswith(SHARED)}
    # файл во вложенной папке, который есть только у одного API (D3D12/D3D12Core.dll), остаётся на месте: другим он не мешает
    alone = {name for name in moved if "/" in name and sum((Path(player) / name).is_file() for player in players.values()) == 1}
    moved -= alone
    if any("/" in name for name in moved):
        raise ValueError(f"graphics: {sorted(moved)}")          # движок ищет файлы API только в самой папке, без вложенных
    shutil.rmtree(out, ignore_errors=True)
    shutil.copytree(players[order[0]], out, symlinks=True)
    for name in alone:                                          # свой файл не главного API — тоже в корень, на его место
        owner = next(Path(player) for player in players.values() if (Path(player) / name).is_file())
        (out / name).parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(owner / name, out / name)
    for api, folder in players.items():
        place = out / FOLDER / api
        place.mkdir(parents=True, exist_ok=True)
        for name in moved:
            if (Path(folder) / name).is_file():
                shutil.copy2(Path(folder) / name, place / name)
    for name in moved:
        (out / name).unlink(missing_ok=True)
    for deps in out.glob("*.deps.json"):
        _forget(deps, moved)
    (out / FOLDER / ORDER).write_text("\n".join(order) + "\n", encoding="utf-8")
    return moved


def _forget(deps, moved):
    """Убрать перенесённые файлы из описания программы: иначе .NET ищет их в корне и не запускается."""
    data = json.loads(deps.read_text(encoding="utf-8"))
    for libraries in data.get("targets", {}).values():
        for library in libraries.values():
            for section in ("runtime", "native"):
                assets = library.get(section)
                if isinstance(assets, dict):
                    for path in [asset for asset in assets if Path(asset).name in moved]:
                        del assets[path]
    deps.write_text(json.dumps(data, indent=2), encoding="utf-8")

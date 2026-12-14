"""Пони из Pony Creator (её просьба 10.12: «лучше Пони и пони из Pony Creator, интеграцию с которой ты могла бы
подключить»). Файл .pony в проекте — рядом появляется .glb: Pony Creator запекает её без окна
(`main.py --export`, то же, что его Ctrl+E). Кости — те же, что у Пони, поэтому анимации WWT на ней играют.

Где Pony Creator: переменная PG_PONY_CREATOR (папка с main.py), иначе — рядом с PG Engine: «Git Projects/Pony Creator»."""
import os
from pathlib import Path
import shutil
import subprocess
import sys

from ..kit import ROOT

SUFFIX = ".pony"


def folder():
    """Папка Pony Creator с main.py или None — не найден."""
    for place in (os.environ.get("PG_PONY_CREATOR"), ROOT.parents[2] / "Pony Creator"):
        if place and (Path(place) / "main.py").is_file():
            return Path(place)
    return None


def command(source, target):
    """(программа, аргументы) для QProcess или None — Pony Creator не найден."""
    found = folder()
    python = sys.executable or shutil.which("python3")
    return (python, [str(found / "main.py"), "--export", str(source), str(target)]) if found and python else None


def open_window(path):
    """Открыть пони в окне Pony Creator (двойной щелчок в «Проекте»; файла нет — новый пони, Ctrl+S сохранит туда).
    Окно живёт само по себе; сохранила — PonyWatch запечёт .glb заново. False — Pony Creator не найден."""
    from PyQt6.QtCore import QProcess
    found = folder()
    python = sys.executable or shutil.which("python3")
    return bool(found and python) and QProcess.startDetached(python, [str(found / "main.py"), str(path)], str(found))[0]


def stale(source):
    """Пони пересохранили после того, как сделали .glb (или .glb ещё нет): пора запечь заново."""
    source = Path(source)
    target = source.with_suffix(".glb")
    return not target.exists() or target.stat().st_mtime < source.stat().st_mtime


def convert_now(source, timeout=300):
    """Без окна и сразу. Готовый .glb рядом или None."""
    source = Path(source)
    target = source.with_suffix(".glb")
    draft = source.with_name(f".{source.stem}.new.glb")
    if not stale(source):
        return target
    if (run := command(source, draft)) is None:
        return None
    try:
        subprocess.run([run[0], *run[1]], capture_output=True, timeout=timeout, check=False,
                       env={**os.environ, "QT_QPA_PLATFORM": "offscreen"})
    except (OSError, subprocess.TimeoutExpired):
        return None
    if not draft.exists():
        return None
    draft.replace(target)
    return target

"""ffmpeg в собранную игру (её список 09.12: «ffmpeg в собранную игру»). Видео в игре разбирает ffmpeg — отдельная программа
рядом с движком (engine/src/PG.Rendering/Assets/VideoFiles.cs ищет её в папке Engine). Класть можно только переносную сборку,
и лицензия важна: системный ffmpeg Linux обычно собран под GPL (с x264/x265) и тянет сотни библиотек — для игры нужен
отдельный файл под LGPL. Здесь — проверить файл, не запуская его, и положить в Engine.

Как собран ffmpeg, написано в нём самом: строка configuration с --enable-gpl / --enable-nonfree."""
import shutil
import stat
from dataclasses import dataclass
from pathlib import Path

LINUX, WINDOWS = "linux-x64", "win-x64"


@dataclass(frozen=True)
class Verdict:
    ok: bool                # можно класть
    license: str            # LGPL, GPL, nonfree, ?
    problem: str = ""       # ключ перевода: почему нельзя или о чём предупредить


def check(path, target):
    """Подходит ли файл для игры под target."""
    path = Path(path)
    if not path.is_file():
        return Verdict(False, "?", "build.ffmpeg_missing")
    head = path.read_bytes()
    elf, exe = head[:4] == b"\x7fELF", head[:2] == b"MZ"
    if (target == LINUX and not elf) or (target == WINDOWS and not exe):
        return Verdict(False, "?", "build.ffmpeg_wrong_system")
    if b"--enable-nonfree" in head:
        return Verdict(False, "nonfree", "build.ffmpeg_nonfree")
    if b"--enable-gpl" in head:
        return Verdict(True, "GPL", "build.ffmpeg_gpl")
    return Verdict(True, "LGPL")


def put(path, engine, target):
    """Положить в папку Engine игры под именем, которое ищет движок."""
    out = Path(engine) / ("ffmpeg.exe" if target == WINDOWS else "ffmpeg")
    out.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(path, out)
    out.chmod(out.stat().st_mode | stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH)
    return out


def license_text(verdict):
    """Строка в Licenses.txt игры."""
    kind = "GNU GPL 2.0+" if verdict.license == "GPL" else "GNU LGPL 2.1+"
    return (f"FFmpeg (Engine/ffmpeg — отдельная программа, разбирает видео)\n  {kind}. FFmpeg developers\n"
            "  https://ffmpeg.org — исходники: https://ffmpeg.org/download.html\n")

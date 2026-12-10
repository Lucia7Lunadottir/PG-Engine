"""Движок запускается не из папки сборки, а из её копии рядом (run-<отпечаток>). Тогда сборку можно делать, пока редактор открыт:
она пишет в папку сборки, а работающий движок держит свою копию и не падает. Новая сборка — новая копия, процессы движка
перезапускаются на ней (app/engine_watch.py). На Btrfs копия делается мгновенно и места не занимает (--reflink)."""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess

KEEP = 3                        # столько последних копий оставлять: на старой ещё может доигрывать игра


def stamp(folder):
    """Отпечаток сборки: время и размер библиотек движка. Пока сборка пишет файлы, он меняется."""
    try:
        return tuple(sorted((p.name, p.stat().st_mtime_ns, p.stat().st_size) for p in Path(folder).glob("PG.*.dll")))
    except OSError:
        return None


def running(host):
    """Путь к PG.EditorHost.dll в копии этой сборки; не вышло скопировать — сама папка сборки, как раньше."""
    from .process import HOST         # здесь, а не наверху: process.py сам берёт running отсюда
    host = Path(host)
    if host != HOST or not host.exists():
        return host
    source = host.parent
    target = source.parent / f"run-{hashlib.sha1(repr(stamp(source)).encode()).hexdigest()[:12]}"
    if not target.exists():
        draft = source.parent / f".{target.name}.{os.getpid()}"
        shutil.rmtree(draft, ignore_errors=True)
        if subprocess.run(["cp", "-r", "--reflink=auto", str(source), str(draft)], capture_output=True).returncode != 0:
            shutil.rmtree(draft, ignore_errors=True)
            return host
        draft.rename(target)
        _prune(source.parent, target)
    os.utime(target)
    return target / host.name


def _prune(folder, current):
    """Старые копии — свои же, сделанные редактором: оставляем несколько последних."""
    old = sorted((p for p in folder.glob("run-*") if p != current), key=lambda p: p.stat().st_mtime, reverse=True)
    for path in old[KEEP - 1:]:
        shutil.rmtree(path, ignore_errors=True)

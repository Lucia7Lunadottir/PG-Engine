"""Движок запускается не из папки сборки, а из её копии рядом (run-<отпечаток>). Тогда сборку можно делать, пока редактор открыт:
она пишет в папку сборки, а работающий движок держит свою копию и не падает. Новая сборка — новая копия, процессы движка
перезапускаются на ней (app/engine_watch.py). На Btrfs копия делается мгновенно и места не занимает (--reflink)."""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys

KEEP = 3                        # столько последних копий оставлять: на старой ещё может доигрывать игра


def stamp(folder):
    """Отпечаток сборки: время и размер библиотек движка. Пока сборка пишет файлы, он меняется."""
    try:
        return tuple(sorted((path.name, path.stat().st_mtime_ns, path.stat().st_size) for path in Path(folder).glob("PG.*.dll")))
    except OSError:
        return None


def running(host):
    """Путь к PG.EditorHost.dll в копии этой сборки; не вышло скопировать — сама папка сборки, как раньше."""
    from .process import HOST
    host = Path(host)
    if host != HOST or not host.exists():
        return host
    source = host.parent
    target = source.parent / f"run-{hashlib.sha1(repr(stamp(source)).encode()).hexdigest()[:12]}"
    if not target.exists():
        draft = source.parent / f".{target.name}.{os.getpid()}"
        shutil.rmtree(draft, ignore_errors=True)
        if not _copy(source, draft):
            shutil.rmtree(draft, ignore_errors=True)
            return host
        draft.rename(target)
        _prune(source.parent, target)
    os.utime(target)
    return target / host.name


def _copy(source, draft):
    """Копия папки сборки. На Linux — cp --reflink (Btrfs: мгновенно и без места), на Windows cp нет — обычная копия."""
    if sys.platform == "win32":
        try:
            shutil.copytree(source, draft)
        except OSError:
            return False
        return True
    return subprocess.run(["cp", "-r", "--reflink=auto", str(source), str(draft)], capture_output=True).returncode == 0


def _prune(folder, current):
    """Старые копии — свои же, сделанные редактором: оставляем несколько последних."""
    old = sorted((path for path in folder.glob("run-*") if path != current), key=lambda path: path.stat().st_mtime, reverse=True)
    for path in old[KEEP - 1:]:
        shutil.rmtree(path, ignore_errors=True)

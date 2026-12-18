"""Собрать движок при запуске, если его исходники изменились. Идёт под заставкой."""
import os
from pathlib import Path
import sys

from PyQt6.QtCore import QEventLoop, QProcess, QTimer

from ..engine.process import HOST
from ..kit import ROOT

ENGINE = ROOT.parents[1] / "engine"
SKIP = {"bin", "obj", "build", "build-win", "tests", "packages"}
USUAL = 8.0                     # секунд: столько обычно занимает сборка, по ней движется полоса
TICK = 50


def newest(folder):
    """Время самой свежей правки исходников."""
    latest = 0.0
    for place, folders, files in os.walk(folder):
        folders[:] = [folder for folder in folders if folder not in SKIP and not folder.startswith(".")]
        for name in files:
            if not name.endswith((".md", ".sh")):
                latest = max(latest, os.stat(Path(place) / name).st_mtime)
    return latest


def needed(host=HOST, engine=ENGINE):
    if sys.platform == "win32" or not (engine / "build.sh").exists():
        return False            # на Windows приезжает уже собранным
    return not host.exists() or newest(engine) > host.stat().st_mtime


def build(splash, start, end, script=ENGINE / "build.sh", host=HOST):
    """Полоса идёт от start до end. Возвращает ошибку или пустую строку."""
    process = QProcess()
    loop = QEventLoop()
    timer = QTimer()
    seconds = [0.0]
    process.setProcessChannelMode(QProcess.ProcessChannelMode.MergedChannels)
    process.finished.connect(lambda *_: loop.quit())
    process.errorOccurred.connect(lambda _error: loop.quit())

    def tick():
        """Сколько осталось, никто не знает: полоса замедляется к концу, но не встаёт."""
        seconds[0] += TICK / 1000
        splash.part = start + (end - start) * (1 - 2 ** (-seconds[0] * 2 / USUAL))
    timer.timeout.connect(tick)
    timer.start(TICK)
    process.start(str(script))
    if process.state() != QProcess.ProcessState.NotRunning:
        loop.exec()
    timer.stop()
    text = bytes(process.readAll()).decode(errors="replace")
    if process.error() == QProcess.ProcessError.FailedToStart or process.exitCode() != 0:
        return text.strip() or process.errorString()
    if host.exists():
        host.touch()            # даже если собирать оказалось нечего: в следующий раз не проверять снова
    return ""

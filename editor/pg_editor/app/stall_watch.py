"""Запись зависаний редактора: где стоял код, когда окно не отвечало дольше STALL секунд.

Раз в TICK мс ставится будильник faulthandler на STALL секунд и снимается на следующем тике. Окно зависло — тика нет,
будильник срабатывает и пишет в LOG, какие строки Python сейчас работают (все потоки). Ничего не мешает: работает
сам Python, без замедления. Читать: ~/.cache/pg-engine/stalls.log (новое в конце).
"""
import faulthandler
import time
from pathlib import Path

from PyQt6.QtCore import QTimer

LOG = Path.home() / ".cache/pg-engine/stalls.log"
TICK = 50
STALL = 0.25
KEEP_BYTES = 2_000_000


class StallWatch:
    def __init__(self, parent, log=None):
        log = log or LOG
        log.parent.mkdir(parents=True, exist_ok=True)
        if log.exists() and log.stat().st_size > KEEP_BYTES:
            log.unlink()                                # старое не копим
        self.file = open(log, "a", encoding="utf-8")
        self.file.write(f"\n=== запуск {time.strftime('%Y-%m-%d %H:%M:%S')}\n")
        self.file.flush()
        self.timer = QTimer(parent)
        self.timer.timeout.connect(self._tick)
        self.timer.start(TICK)

    def _tick(self):
        faulthandler.cancel_dump_traceback_later()
        faulthandler.dump_traceback_later(STALL, repeat=False, file=self.file)

    def stop(self):
        self.timer.stop()
        faulthandler.cancel_dump_traceback_later()
        self.file.close()

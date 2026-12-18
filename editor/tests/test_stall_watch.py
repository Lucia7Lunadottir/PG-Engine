"""Запись зависаний: окно зависло дольше 0,25 с — в журнале строка, где стоял код."""
import time

from PyQt6.QtCore import QObject
from PyQt6.QtWidgets import QApplication

from pg_editor.app.stall_watch import StallWatch


def slow_handler():
    time.sleep(0.6)


def test_stall_is_written_with_where_it_stood(tmp_path):
    log = tmp_path / "stalls.log"
    owner = QObject()
    watch = StallWatch(owner, log)
    for _ in range(4):
        QApplication.processEvents()
        time.sleep(0.06)
    QApplication.processEvents()
    slow_handler()
    QApplication.processEvents()
    watch.stop()
    text = log.read_text(encoding="utf-8")
    assert "slow_handler" in text, text

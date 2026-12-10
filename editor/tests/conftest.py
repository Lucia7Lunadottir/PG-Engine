"""Тесты не трогают настоящие настройки и ничего не показывают на экране."""
import atexit
import os
from pathlib import Path
import shutil
import sys
import tempfile

_box = tempfile.mkdtemp(prefix="pg-tests-")
atexit.register(shutil.rmtree, _box, ignore_errors=True)
for name in ("XDG_CONFIG_HOME", "XDG_CACHE_HOME"):
    os.environ[name] = _box
os.environ["QT_QPA_PLATFORM"] = "offscreen"
os.environ["PG_SILENT"] = "1"            # звук считается, но в колонки не идёт
os.environ["PG_SHADER_LINKS"] = "1"      # тестовый проект ссылается на общий кэш шейдеров, а не копирует 280 МБ
os.environ["EQUESTRIA_LANG"] = "ru"
sys.path.insert(0, str(Path(__file__).parents[1]))

import pytest  # noqa: E402
from PyQt6.QtCore import QEvent, QSettings  # noqa: E402
from PyQt6.QtWidgets import QApplication  # noqa: E402

QSettings.setPath(QSettings.Format.NativeFormat, QSettings.Scope.UserScope, _box)
_app = QApplication([])
_app.setApplicationName("pg-engine-tests")
_app.setStyle("Fusion")
_errors = []
sys.excepthook = lambda *e: _errors.append(e)

from pg_editor import kit
_themes = kit.qt.ThemeManager(_app, (kit.ROOT / "style.qss").read_text())


@pytest.fixture(autouse=True)
def fresh_layout():
    """Каждый тест — с настройками окна по умолчанию. Закрытое окно записывает свои (раскладку, «Игра рядом со Сценой»),
    и следующий тест открывался с ними: после test_timeline_edit «Игра» стояла сбоку 276×270 — и субтитры в
    test_timeline «пропадали». Настройки тестов — в своей временной папке, её настройки редактора не трогаются."""
    settings = QSettings("PG Engine", "Editor")
    settings.clear()
    settings.sync()


@pytest.fixture
def win():
    from pg_editor.app.main_window import MainWindow
    _errors.clear()
    w = MainWindow(_themes)
    w.show()
    w.extensions.windows.front_new = False  # тесты старых «Свойств» щёлкают по ним: пусть они будут впереди
    _app.processEvents()
    yield w
    _app.processEvents()
    w.doc.undo.setClean()
    w.workspace.can_discard = lambda: True  # поздний ответ процесса окон мог снова «испачкать» сцену: окно «Сохранить?» повесило бы тест
    w.close()
    w.deleteLater()                         # закрытое окно не должно жить дальше: иначе смена темы перерисовывает и его
    _app.sendPostedEvents(None, QEvent.Type.DeferredDelete)
    assert not _errors, _errors       # ошибка внутри обработчика Qt = провал теста

"""Заставка."""
from types import SimpleNamespace

import pytest
from PyQt6.QtCore import QObject, pyqtSignal
from PyQt6.QtWidgets import QWidget

from pg_editor.app.splash import LOGO, Splash, app_icon


class Engine(QObject):
    ready, lost = pyqtSignal(str), pyqtSignal(str)
    alive, host = False, LOGO                   # файл, который точно есть


@pytest.fixture
def waiting(win):
    window, splash = QWidget(), Splash()
    window.engine = Engine()
    splash.show()
    splash.step(.5, "splash.engine")
    splash.wait_for(window)
    return splash, window


def test_logo_is_there(win):
    assert LOGO.exists() and not app_icon().isNull()


@pytest.mark.parametrize("signal", ["ready", "lost"])
def test_window_waits_for_the_engine(waiting, signal):
    splash, window = waiting
    assert splash.isVisible() and not window.isVisible()
    getattr(window.engine, signal).emit("x")
    assert window.isVisible() and not splash.isVisible()
    window.engine.ready.emit("x")               # второй раз — ничего страшного


@pytest.mark.parametrize("engine", [None, SimpleNamespace(alive=True, host=LOGO), SimpleNamespace(alive=False, host=LOGO.with_name("нет"))])
def test_window_does_not_wait_in_vain(win, engine):
    window, splash = QWidget(), Splash()
    window.engine = engine
    splash.wait_for(window)
    assert window.isVisible()

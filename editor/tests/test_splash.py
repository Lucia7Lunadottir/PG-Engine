"""Заставка."""
import os
from types import SimpleNamespace

import pytest
from PyQt6.QtCore import QObject, pyqtSignal
from PyQt6.QtWidgets import QWidget

from pg_editor.app import engine_build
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


def test_builds_only_when_sources_are_newer(tmp_path):
    engine, host = tmp_path / "engine", tmp_path / "host.dll"
    (engine / "src/bin").mkdir(parents=True)
    (engine / "build.sh").write_text("")
    (engine / "src/A.cs").write_text("")
    assert engine_build.needed(host, engine)                     # движка ещё нет
    host.write_text("")
    os.utime(host, (2e9, 2e9))
    assert not engine_build.needed(host, engine)
    (engine / "src/bin/x.dll").write_text("")
    os.utime(engine / "src/bin/x.dll", (3e9, 3e9))
    assert not engine_build.needed(host, engine)                 # готовое — не исходник
    os.utime(engine / "src/A.cs", (3e9, 3e9))
    assert engine_build.needed(host, engine)


@pytest.mark.parametrize("body,trouble", [("sleep 0.4", ""), ("echo беда; exit 1", "беда"), (None, "x")])
def test_build_goes_under_the_splash(win, tmp_path, body, trouble):
    script, splash = tmp_path / "build.sh", Splash()
    if body:
        script.write_text(f"#!/bin/sh\n{body}\n")
        script.chmod(0o755)
    splash.show()
    found = engine_build.build(splash, .1, .6, script, tmp_path / "host.dll")
    assert bool(found) == bool(trouble) and (trouble in found or not body)
    assert .1 <= max(splash.part, .1) < .6

"""Движок пересобрали при открытом редакторе: перезапускаются только его процессы, сцена остаётся (её просьба 09.12)."""
import os

from PyQt6.QtCore import QObject

from pg_editor.app.engine_watch import EngineWatch
from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot, wait                 # noqa: F401
from test_play import game, pause                                 # noqa: F401


class Window(QObject):
    engine = None

    class extensions:                                            # noqa: N801
        process = None


def test_a_rebuild_is_noticed_once_the_files_stop_changing_and_not_too_often(tmp_path):
    """Её просьба 10.12: не каждые 2 секунды, а по требованию и когда окно снова активно, но не чаще раза в несколько секунд."""
    dll = tmp_path / "PG.Core.dll"
    dll.write_bytes(b"one")
    watch, heard = EngineWatch(Window(), tmp_path, calm=60_000, settle=50), []
    watch.rebuilt.disconnect()
    watch.rebuilt.connect(lambda: heard.append(1))
    assert not watch.check()                                     # ничего не менялось
    dll.write_bytes(b"two!")
    os.utime(dll, ns=(1, 1))
    assert not watch.check()                                     # окно свернули и развернули сразу — рано, не смотрим
    assert watch.check(now=True)                                 # по пункту меню — сразу
    os.utime(dll, ns=(2, 2))                                     # сборка ещё пишет
    pause(80)
    assert heard == []
    pause(150)
    assert heard == [1]                                          # затихло — пересобран
    assert not watch.check(now=True) and heard == [1]            # второй раз то же самое не считается


@built
def test_the_scene_engine_restarts_and_shows_the_same_scene(real):        # noqa: F811
    cube, sun = presets.make(real.doc, "cube"), presets.make(real.doc, "light")
    cube["components"]["MeshRenderer"]["Color"] = "#ff0000"
    sun["components"]["Transform"]["Rotation"] = [-60, 30, 0]
    real.doc.reset({"scene": {"c": cube, "l": sun}})
    camera = OrbitCamera()
    camera.look_from("front")
    before = shoot(real, camera, 3)
    pid = real.process.processId()
    real.reload()
    wait(lambda: real.alive, 30000)
    assert real.process.processId() != pid                       # новый процесс — с новыми файлами движка
    after = shoot(real, camera, 3)
    red = lambda image: sum(1 for x in range(0, image.width(), 4) for y in range(0, image.height(), 4)       # noqa: E731
                            if (color := image.pixelColor(x, y)).red() > 120 and color.green() < 80)
    assert red(before) > 15 and abs(red(after) - red(before)) < red(before) * .05, (red(before), red(after))


@built
def test_csharp_windows_come_back_after_a_rebuild(game):                  # noqa: F811
    from test_inspector_widgets import view_of
    win = game
    view_of(win)
    lamp = presets.create(win.doc, "lamp")
    win.doc.select("scene", [lamp])
    wait(lambda: view_of(win).widget_of("Intensity") is not None, 20000)
    before = win.extensions.process
    win.extensions.engine_watch.rebuilt.emit()
    assert win.extensions.process is not before
    wait(lambda: view_of(win).widget_of("Intensity") is not None, 30000)       # окно на месте и снова показывает выделенное


def test_newer_sources_are_built_in_the_background_and_then_reloaded(tmp_path):
    """Её слова 10.12: «я думала, сделали, чтобы он сам пересобирался». Исходники новее сборки — редактор собирает сам."""
    build, engine = tmp_path / "bin", tmp_path / "engine"
    build.mkdir()
    engine.mkdir()
    (build / "PG.EditorHost.dll").write_bytes(b"old")
    os.utime(build / "PG.EditorHost.dll", ns=(1, 1))
    (engine / "Lamp.cs").write_text("// правка")
    script = engine / "build.sh"
    script.write_text(f"#!/bin/sh\necho new > '{build}/PG.Core.dll'\n")
    script.chmod(0o755)
    watch, heard = EngineWatch(Window(), build, calm=0, settle=50, sources=engine), []
    watch.rebuilt.disconnect()
    watch.rebuilt.connect(lambda: heard.append(1))
    assert watch.check(now=True) and watch.busy()
    wait(lambda: heard == [1], 10000)
    assert (build / "PG.Core.dll").exists() and not watch.busy()
    assert not watch.check(now=True)                             # собрано — второй раз не собирает

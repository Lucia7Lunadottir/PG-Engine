"""Пони из Pony Creator (её 10.12): .pony в проекте — рядом .glb, запечённый Pony Creator без окна, со скелетом Пони."""
import os
from pathlib import Path
import subprocess
import sys

import pytest

from pg_editor.core.assets import glb
from pg_editor.engine import pony_creator
from test_engine import wait
from test_play import game                                       # noqa: F401

HOME = Path(__file__).resolve().parents[3] / "Pony Creator"
FOUND = Path(os.environ.get("PG_PONY_CREATOR", HOME))
needs = pytest.mark.skipif(not (FOUND / "main.py").is_file(), reason="нет Pony Creator рядом")

MAKE = """
import sys; sys.path.insert(0, sys.argv[1])
from PyQt6.QtWidgets import QApplication
app = QApplication([])
from pony_creator.character.character import Character
from pony_creator.character.randomizer import Randomizer
from pony_creator import document
from pony_creator.export_cli import _NoView
from pony_creator.ui.creator import Creator
from pony_creator.ui.paint_bridge import PaintBridge
from pony_creator.i18n import Translator, system_language
c = Creator(_NoView())
pony = Randomizer(c.sliders, c.workshop.hair_specs).make(Character(), 7)
paint = PaintBridge(c.workshop, _NoView(), Translator(system_language()), c.history)
document.save(sys.argv[2], pony, paint.fresh_textures())
"""


def _pony(path):
    subprocess.run([sys.executable, "-c", MAKE, str(FOUND), str(path)], check=True, timeout=120, env={**os.environ, "QT_QPA_PLATFORM": "offscreen"})
    return path


@needs
def test_pony_becomes_a_model_with_pony_bones(game, tmp_path, monkeypatch):     # noqa: F811
    monkeypatch.setenv("PG_PONY_CREATOR", str(FOUND))
    (tmp_path.parent / "outside").mkdir(exist_ok=True)
    star = _pony(tmp_path.parent / "outside" / "Star.pony")       # бросили в «Проект» с диска: ляжет в Models
    game.assets.bring_all([star], None)
    model = tmp_path / "Models/Star.glb"
    wait(lambda: model.exists(), 120000)
    bones = glb.bones(model)
    assert {"Spine", "Head"} <= set(bones) or len(bones) > 50, bones[:10]      # тот же скелет, что у Пони
    before = model.stat().st_mtime
    os.utime(tmp_path / "Models/Star.pony")                          # пересохранили в Pony Creator
    game.assets.ponies.check()
    wait(lambda: model.stat().st_mtime > before, 120000)


def test_without_pony_creator_it_says_where_to_put_it(monkeypatch, tmp_path):
    monkeypatch.setenv("PG_PONY_CREATOR", str(tmp_path / "nowhere"))
    monkeypatch.setattr(pony_creator, "ROOT", tmp_path / "a/b/c")
    assert pony_creator.folder() is None and pony_creator.command(tmp_path / "x.pony", tmp_path / "x.glb") is None


def test_pony_opens_in_pony_creator_from_the_project(win, tmp_path, monkeypatch, caplog):
    """Её 14.12: «интеграцию с Pony Creator не увидела». Двойной щелчок по .pony — окно Pony Creator с этим пони
    (`main.py путь`), «Создать → Пони» — новый пони; Pony Creator не нашёлся — сказать, где его ждут."""
    from PyQt6.QtCore import QProcess
    from PyQt6.QtWidgets import QMenu
    from pg_editor.panels.project import panel as project_panel
    from pg_editor.app import pony_watch
    from pg_editor.panels.project.new_menu import fill_new
    started = []
    monkeypatch.setattr(QProcess, "startDetached", lambda program, args, where: started.append(args) or (True, 1))
    monkeypatch.setattr(pony_creator, "folder", lambda: tmp_path / "PC")
    assert project_panel.OPENS[".pony"] == "pony_requested"          # не запекать молча, а открыть
    panel = win.files
    panel.pony_requested.emit(str(tmp_path / "Hero.pony"))
    assert started[-1] == [str(tmp_path / "PC/main.py"), str(tmp_path / "Hero.pony")]
    menu = QMenu()
    fill_new(menu, panel, tmp_path)
    next(a for a in menu.actions() if a.text() == "Пони (Pony Creator)").trigger()
    assert started[-1] == [str(tmp_path / "PC/main.py"), str(tmp_path / "Pony.pony")]
    monkeypatch.setattr(pony_creator, "folder", lambda: None)
    caplog.set_level("ERROR", logger=pony_watch.log.name)
    panel.pony_requested.emit(str(tmp_path / "Hero.pony"))
    assert "PG_PONY_CREATOR" in caplog.text


@needs
def test_pony_creator_opens_the_file_it_was_given(tmp_path):
    """Настоящий Pony Creator: `main.py путь.pony` открывает окно с этим файлом (проверка — его окно, offscreen, без показа)."""
    code = ("import sys; sys.path.insert(0, sys.argv[1]); from PyQt6.QtWidgets import QApplication; app = QApplication([]);"
            "from pony_creator.ui.main_window import MainWindow; from pony_creator.i18n import Translator;"
            "w = MainWindow(Translator('ru')); w.open_path(sys.argv[2]); w.save_preset(); print(w.windowTitle())")
    done = subprocess.run([sys.executable, "-c", code, str(FOUND), str(tmp_path / "Hero.pony")], capture_output=True, text=True, timeout=120,
                          env={**os.environ, "QT_QPA_PLATFORM": "offscreen"})
    assert "Hero.pony" in done.stdout and (tmp_path / "Hero.pony").is_file(), done.stderr[-500:]

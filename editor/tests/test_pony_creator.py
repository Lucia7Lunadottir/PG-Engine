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

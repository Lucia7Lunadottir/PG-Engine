"""«Проект» → правая кнопка → Создать → Сцену (её 11.12: «нельзя создать сцену в панели Проект»)."""
import json

from PyQt6.QtWidgets import QMenu

from pg_editor.panels.project.new_menu import fill_new


def test_new_scene_from_project_menu(win, tmp_path, monkeypatch):
    renamed = []
    monkeypatch.setattr(win.files, "rename", renamed.append)
    menu = QMenu()
    fill_new(menu, win.files, tmp_path)
    scene = next(a for a in menu.actions() if a.text() == "Сцену")
    open_before = win.doc.path
    scene.trigger()
    scene.trigger()                                              # второе имя не затирает первое
    made = [tmp_path / "Scene.pgscene", tmp_path / "Scene 2.pgscene"]
    assert all(p.exists() for p in made) and renamed == [str(p) for p in made]
    items = json.loads(made[0].read_text())["scene"].values()
    assert {"Camera", "Light"} <= {c for e in items for c in e["components"]}      # как «Файл → Новая сцена»
    assert win.doc.path == open_before                           # открытая сцена осталась открытой

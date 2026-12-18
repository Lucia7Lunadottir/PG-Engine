"""«Проект» → правая кнопка → Создать → Сцену (её 11.12: «нельзя создать сцену в панели Проект»)."""
import json

from pg_editor.app import project_menu


def test_new_scene_from_project_menu(win, tmp_path, monkeypatch):
    renamed = []
    monkeypatch.setattr(win.files, "rename", renamed.append)
    win.files.set_root(tmp_path)
    scene = next(item for item in project_menu.items(win.files, None) if item["title"] == "Сцену")
    open_before = win.doc.path
    for _ in range(2):                                           # второе имя не затирает первое
        assert project_menu.run(win.files, scene["do"], scene["arg"], None)
    made = [tmp_path / "Scene.pgscene", tmp_path / "Scene 2.pgscene"]
    assert all(path.exists() for path in made) and renamed == [str(path) for path in made]
    items = json.loads(made[0].read_text())["scene"].values()
    assert {"Camera", "Light"} <= {component for item in items for component in item["components"]}      # как «Файл → Новая сцена»
    assert win.doc.path == open_before                           # открытая сцена осталась открытой

from helpers import run
import json

import pytest
from PyQt6.QtCore import QMimeData, QPointF, Qt, QUrl
from PyQt6.QtGui import QDropEvent, QVector3D
from PyQt6.QtWidgets import QApplication

from pg_editor.core import prefabs, presets
from pg_editor.core.assets.prefab_files import parse
from test_tools import at, place


@pytest.fixture
def project(win, tmp_path, monkeypatch):
    win.told = []
    monkeypatch.setattr("pg_editor.app.workspace.QMessageBox.information", lambda *a: win.told.append(a[-1]))
    monkeypatch.setattr("pg_editor.app.workspace.QMessageBox.warning", lambda *a: win.told.append(a[-1]))
    win.workspace.make_project(tmp_path)
    return win


def house(win):
    """Объект с ребёнком, превращённый в префаб. (корень, ребёнок, ключ)"""
    root = place(win, "cube", 0, .5, 0)
    child = place(win, "light", 0, 1, 0, parent=root)
    win.doc.select("scene", [root])
    win.workspace.create_prefab()
    return root, child, win.doc.data["scene"][root]["source"]["prefab"]


def put(win, key, x):
    return prefabs.instantiate(win.doc, key, win.doc.data["prefabs"][key], QVector3D(x, 0, 0))


def child_of(win, root):
    return next(i for i, e in win.doc.data["scene"].items() if e["parent"] == root)


def set_(win, i, component, field, value):
    win.doc.patch("x", "scene", i, ["components", component, field], value)


def get(win, i, component, field):
    return win.doc.data["scene"][i]["components"][component][field]


def test_apply_changes_all_copies_but_keeps_their_own(project):
    win = project
    a, a_light, key = house(win)
    b, c = put(win, key, 5), put(win, key, 10)
    set_(win, child_of(win, c), "Light", "Color", "#00ff00")            # правка только в c
    set_(win, a_light, "Light", "Color", "#ff0000")
    set_(win, a_light, "Light", "Intensity", 7.0)
    assert prefabs.find(win.doc, a_light).is_modified() and not prefabs.find(win.doc, b).is_modified()
    count = win.doc.undo.count()
    prefabs.apply(win.doc, a_light)
    assert get(win, child_of(win, b), "Light", "Color") == "#ff0000"
    assert get(win, child_of(win, c), "Light", "Color") == "#00ff00"    # своё осталось
    assert get(win, child_of(win, c), "Light", "Intensity") == 7.0      # остальное обновилось
    assert [at(win, i).x() for i in (a, b, c)] == [0, 5, 10]
    assert not prefabs.find(win.doc, a).is_modified() and win.doc.undo.count() == count + 1
    win.doc.undo.undo()
    assert get(win, child_of(win, b), "Light", "Color") == "#fff2cc"


def test_apply_added_and_removed_objects(project):
    win = project
    a, a_light, key = house(win)
    b = put(win, key, 5)
    place(win, "tree", 1, 0, 0, parent=a)
    win.doc.delete("x", "scene", [a_light])
    prefabs.apply(win.doc, a)
    names = [e["name"] for e in win.doc.data["scene"].values() if e["parent"] == b]
    assert names == ["Tree"]
    assert not prefabs.find(win.doc, b).is_modified() and not prefabs.find(win.doc, a).is_modified()


def test_apply_added_component(project):
    win = project
    a, _light, key = house(win)
    b = put(win, key, 5)
    win.doc.select("scene", [a])
    win.inspector.add_component("RigidBody")
    prefabs.apply(win.doc, a)
    assert "RigidBody" in win.doc.data["scene"][b]["components"]


def test_revert_and_unpack(project):
    win = project
    a, light, key = house(win)
    b = put(win, key, 5)
    set_(win, b, "MeshRenderer", "Color", "#123456")
    set_(win, b, "Transform", "Scale", [3, 3, 3])
    set_(win, child_of(win, b), "Transform", "Position", [9, 9, 9])
    prefabs.revert(win.doc, b)
    assert not prefabs.find(win.doc, b).is_modified() and at(win, b).x() == 5
    assert get(win, child_of(win, b), "Transform", "Position") == [0, 1, 0]
    win.doc.delete("x", "scene", [child_of(win, b)])
    prefabs.revert(win.doc, b)
    assert get(win, child_of(win, b), "Light", "Intensity") == 1
    prefabs.unpack(win.doc, b)
    assert prefabs.find(win.doc, b) is None and prefabs.find(win.doc, child_of(win, b)) is None
    assert prefabs.find(win.doc, light).root == a


def test_duplicate_is_also_a_copy(project):
    win = project
    a, a_light, _key = house(win)
    copy = win.doc.duplicate("x", "scene", [a])[a]
    set_(win, a_light, "Light", "Intensity", 9.0)
    prefabs.apply(win.doc, a)
    assert get(win, child_of(win, copy), "Light", "Intensity") == 9.0


def test_rules_are_explained(project):
    win = project
    a, _light, _key = house(win)
    win.workspace.create_prefab()               # уже префаб
    win.doc.select("scene", [])
    win.workspace.create_prefab()               # ничего не выбрано
    from pg_editor.core import scene_ops
    scene_ops.create_folder(win.doc, "F")
    win.workspace.create_prefab()               # папка
    assert len(win.told) == 3 and len(win.doc.data["prefabs"]) == 1


def test_files_and_other_scene_gets_update(project, tmp_path):
    win = project
    a, a_light, key = house(win)
    file = tmp_path / key
    assert file.exists()
    first = tmp_path / "Scenes/Main.pgscene"
    assert win.workspace.save()
    second = tmp_path / "Scenes/Second.pgscene"
    assert win.workspace.save_to(second)        # та же сцена под другим именем
    set_(win, a_light, "Light", "Intensity", 4.0)
    prefabs.apply(win.doc, a)
    assert json.loads(file.read_text())["items"] != win.doc.data["prefabs"][key]["items"]
    win.workspace.save()
    assert parse(file.read_text()) == win.doc.data["prefabs"][key]
    assert win.workspace.load(first)            # в первой сцене свет обновился сам
    light = next(i for i, e in win.doc.data["scene"].items() if e.get("source") and "Light" in e["components"])
    assert get(win, light, "Light", "Intensity") == 4.0 and win.isWindowModified()
    # испорченный файл: сцена открывается, файл не затирается
    win.doc.undo.setClean()
    file.write_text("мусор")
    assert win.workspace.load(first) and prefabs.find(win.doc, light)
    win.workspace.save()
    assert file.read_text() == "мусор"


def test_drop_file_on_scene(project, tmp_path):
    win = project
    _a, _light, key = house(win)
    n = len(win.doc.data["scene"])
    mime = QMimeData()
    mime.setUrls([QUrl.fromLocalFile(str(tmp_path / key))])
    pos = win.viewport.context.projector().point(QVector3D(2, 0, 1))
    win.viewport.dropEvent(QDropEvent(pos, Qt.DropAction.CopyAction, mime, Qt.MouseButton.LeftButton,
                                      Qt.KeyboardModifier.NoModifier))
    new = win.doc.selection["scene"][0]
    assert len(win.doc.data["scene"]) == n + 2 and (at(win, new) - QVector3D(2, 0, 1)).length() < .05


def test_prefab_bar_buttons(project):
    win = project
    a, light, _key = house(win)
    win.doc.select("scene", [pony_id(win)])
    assert run(win, "prefab_state", id=pony_id(win)) is None     # не копия префаба — полоски префаба в «Свойствах» нет
    win.doc.select("scene", [a])
    assert run(win, "prefab_state", id=a)["modified"] is False   # копия без правок: «Применить» серая
    set_(win, a, "MeshRenderer", "Color", "#010203")
    assert run(win, "prefab_state", id=a)["modified"] is True
    run(win, "prefab_action", id=a, what="revert")               # «Вернуть»
    QApplication.processEvents()
    assert get(win, a, "MeshRenderer", "Color") == "#b48ce8"


def pony_id(win):
    return next(i for i, e in win.doc.data["scene"].items() if e["name"] == "Pony")

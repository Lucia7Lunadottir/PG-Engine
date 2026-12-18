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
    monkeypatch.setattr("pg_editor.app.workspace.QMessageBox.information", lambda *arguments: win.told.append(arguments[-1]))
    monkeypatch.setattr("pg_editor.app.workspace.QMessageBox.warning", lambda *arguments: win.told.append(arguments[-1]))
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
    return next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["parent"] == root)


def set_(win, entity_id, component, field, value):
    win.doc.patch("x", "scene", entity_id, ["components", component, field], value)


def get(win, entity_id, component, field):
    return win.doc.data["scene"][entity_id]["components"][component][field]


def test_apply_changes_all_copies_but_keeps_their_own(project):
    win = project
    first_house, a_light, key = house(win)
    second_house, third_house = put(win, key, 5), put(win, key, 10)
    set_(win, child_of(win, third_house), "Light", "Color", "#00ff00")            # правка только в c
    set_(win, a_light, "Light", "Color", "#ff0000")
    set_(win, a_light, "Light", "Intensity", 7.0)
    assert prefabs.find(win.doc, a_light).is_modified() and not prefabs.find(win.doc, second_house).is_modified()
    count = win.doc.undo.count()
    prefabs.apply(win.doc, a_light)
    assert get(win, child_of(win, second_house), "Light", "Color") == "#ff0000"
    assert get(win, child_of(win, third_house), "Light", "Color") == "#00ff00"    # своё осталось
    assert get(win, child_of(win, third_house), "Light", "Intensity") == 7.0      # остальное обновилось
    assert [at(win, house_id).x() for house_id in (first_house, second_house, third_house)] == [0, 5, 10]
    assert not prefabs.find(win.doc, first_house).is_modified() and win.doc.undo.count() == count + 1
    win.doc.undo.undo()
    assert get(win, child_of(win, second_house), "Light", "Color") == "#fff2cc"


def test_apply_added_and_removed_objects(project):
    win = project
    first_house, a_light, key = house(win)
    second_house = put(win, key, 5)
    place(win, "tree", 1, 0, 0, parent=first_house)
    win.doc.delete("x", "scene", [a_light])
    prefabs.apply(win.doc, first_house)
    names = [entity["name"] for entity in win.doc.data["scene"].values() if entity["parent"] == second_house]
    assert names == ["Tree"]
    assert not prefabs.find(win.doc, second_house).is_modified() and not prefabs.find(win.doc, first_house).is_modified()


def test_apply_added_component(project):
    win = project
    first_house, _light, key = house(win)
    second_house = put(win, key, 5)
    win.doc.select("scene", [first_house])
    win.inspector.add_component("RigidBody")
    prefabs.apply(win.doc, first_house)
    assert "RigidBody" in win.doc.data["scene"][second_house]["components"]


def test_revert_and_unpack(project):
    win = project
    first_house, light, key = house(win)
    second_house = put(win, key, 5)
    set_(win, second_house, "MeshRenderer", "Color", "#123456")
    set_(win, second_house, "Transform", "Scale", [3, 3, 3])
    set_(win, child_of(win, second_house), "Transform", "Position", [9, 9, 9])
    prefabs.revert(win.doc, second_house)
    assert not prefabs.find(win.doc, second_house).is_modified() and at(win, second_house).x() == 5
    assert get(win, child_of(win, second_house), "Transform", "Position") == [0, 1, 0]
    win.doc.delete("x", "scene", [child_of(win, second_house)])
    prefabs.revert(win.doc, second_house)
    assert get(win, child_of(win, second_house), "Light", "Intensity") == 1
    prefabs.unpack(win.doc, second_house)
    assert prefabs.find(win.doc, second_house) is None and prefabs.find(win.doc, child_of(win, second_house)) is None
    assert prefabs.find(win.doc, light).root == first_house


def test_duplicate_is_also_a_copy(project):
    win = project
    house_id, a_light, _key = house(win)
    copy = win.doc.duplicate("x", "scene", [house_id])[house_id]
    set_(win, a_light, "Light", "Intensity", 9.0)
    prefabs.apply(win.doc, house_id)
    assert get(win, child_of(win, copy), "Light", "Intensity") == 9.0


def test_rules_are_explained(project):
    win = project
    house_id, _light, _key = house(win)
    win.workspace.create_prefab()               # уже префаб
    win.doc.select("scene", [])
    win.workspace.create_prefab()               # ничего не выбрано
    from pg_editor.core import scene_ops
    scene_ops.create_folder(win.doc, "F")
    win.workspace.create_prefab()               # папка
    assert len(win.told) == 3 and len(win.doc.data["prefabs"]) == 1


def test_files_and_other_scene_gets_update(project, tmp_path):
    win = project
    house_id, a_light, key = house(win)
    file = tmp_path / key
    assert file.exists()
    first = tmp_path / "Scenes/Main.pgscene"
    assert win.workspace.save()
    second = tmp_path / "Scenes/Second.pgscene"
    assert win.workspace.save_to(second)        # та же сцена под другим именем
    set_(win, a_light, "Light", "Intensity", 4.0)
    prefabs.apply(win.doc, house_id)
    assert json.loads(file.read_text())["items"] != win.doc.data["prefabs"][key]["items"]
    win.workspace.save()
    assert parse(file.read_text()) == win.doc.data["prefabs"][key]
    assert win.workspace.load(first)            # в первой сцене свет обновился сам
    light = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity.get("source") and "Light" in entity["components"])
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
    count = len(win.doc.data["scene"])
    mime = QMimeData()
    mime.setUrls([QUrl.fromLocalFile(str(tmp_path / key))])
    pos = win.viewport.context.projector().point(QVector3D(2, 0, 1))
    win.viewport.dropEvent(QDropEvent(pos, Qt.DropAction.CopyAction, mime, Qt.MouseButton.LeftButton,
                                      Qt.KeyboardModifier.NoModifier))
    new = win.doc.selection["scene"][0]
    assert len(win.doc.data["scene"]) == count + 2 and (at(win, new) - QVector3D(2, 0, 1)).length() < .05


def test_prefab_bar_buttons(project):
    win = project
    house_id, light, _key = house(win)
    win.doc.select("scene", [pony_id(win)])
    assert run(win, "prefab_state", id=pony_id(win)) is None     # не копия префаба — полоски префаба в «Свойствах» нет
    win.doc.select("scene", [house_id])
    assert run(win, "prefab_state", id=house_id)["modified"] is False   # копия без правок: «Применить» серая
    set_(win, house_id, "MeshRenderer", "Color", "#010203")
    assert run(win, "prefab_state", id=house_id)["modified"] is True
    run(win, "prefab_action", id=house_id, what="revert")               # «Вернуть»
    QApplication.processEvents()
    assert get(win, house_id, "MeshRenderer", "Color") == "#b48ce8"


def pony_id(win):
    return next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")


def test_links_inside_a_copy_lead_to_the_same_copy(project):
    """18.12, её меню из Unity: кнопка «Настройки» копии префаба включала панель образца, а не своей копии — меню не
    открывалось. Как в Unity: ссылки внутри копии (цели событий) — на объекты этой же копии; и у Ctrl+D тоже."""
    win = project
    root = place(win, "cube", 0, .5, 0)
    panel = place(win, "light", 0, 1, 0, parent=root)
    win.doc.patch("x", "scene", root, ["components", "Button"], {"OnClick": [{"object": panel, "call": "GameObject.SetActive", "value": True}]})
    win.doc.select("scene", [root])
    win.workspace.create_prefab()
    key = win.doc.data["scene"][root]["source"]["prefab"]
    inner_panel = win.doc.data["scene"][panel]["source"]["id"]
    assert win.doc.data["prefabs"][key]["items"][win.doc.data["scene"][root]["source"]["id"]]["components"]["Button"]["OnClick"][0]["object"] == inner_panel

    copy = put(win, key, 5)
    copy_panel = child_of(win, copy)
    assert get(win, copy, "Button", "OnClick")[0]["object"] == copy_panel                # своя панель, не образца
    assert not prefabs.find(win.doc, copy).is_modified()                                  # и копия не считается изменённой

    set_(win, root, "Button", "Interactable", False)
    prefabs.apply(win.doc, root)                                                          # правка образца доходит до копии…
    assert get(win, copy, "Button", "Interactable") is False
    assert get(win, copy, "Button", "OnClick")[0]["object"] == copy_panel                 # …а ссылка остаётся на своё

    twin = win.doc.duplicate("x", "scene", [copy])[copy]
    assert get(win, twin, "Button", "OnClick")[0]["object"] == child_of(win, twin)       # Ctrl+D — тоже на своё


def test_prefab_file_dropped_on_hierarchy_goes_into_the_object(project):
    """18.12: префаб нельзя было перетащить из «Проекта» в «Иерархию». Бросили на строку — копия внутри неё."""
    from pg_editor.app.remote_commands import RemoteCommands
    win = project
    _root, _child, key = house(win)
    holder = place(win, "cube", 3, .5, 0)
    from pathlib import Path
    roots = RemoteCommands(win).hierarchy_place_files([str(Path(win.workspace.project) / key)], holder, "into")
    assert len(roots) == 1
    assert win.doc.data["scene"][roots[0]]["parent"] == holder
    assert prefabs.find(win.doc, roots[0]).root == roots[0]


def test_merge_drops_a_field_removed_in_the_prefab():
    """18.12: поле убрали в префабе, в сцене его не трогали — merge возвращал копию служебной метки вместо «нет поля»,
    и сцена с таким объектом не сохранялась (Object of type object is not JSON serializable)."""
    import json
    from pg_editor.core.prefabs import merge
    base = {"States": {"normal": [1], "hover": [2]}, "Keep": 1}
    new = {"States": {"normal": [1]}, "Keep": 1}
    mine = {"States": {"normal": [1], "hover": [2]}, "Keep": 1}
    merged = merge(base, new, mine)
    assert merged == {"States": {"normal": [1]}, "Keep": 1}
    json.dumps(merged)                                            # сохраняется


def test_a_part_moved_to_another_parent_in_the_prefab_moves_in_copies_too(project):
    """18.12: в префабе настроек строки теней переехали во вкладку «Качество», а в копиях сцен остались в «Графике»:
    место частей считалось своим у каждой копии. Своё место — только у корня копии, части стоят, как в образце."""
    win = project
    root = place(win, "cube", 0, .5, 0)
    shelf_a = place(win, "empty", 0, 1, 0, parent=root)
    shelf_b = place(win, "empty", 0, 1, 0, parent=root)
    book = place(win, "light", 0, 1, 0, parent=shelf_a)
    win.doc.select("scene", [root])
    win.workspace.create_prefab()
    key = win.doc.data["scene"][root]["source"]["prefab"]
    holder = place(win, "empty", 5, 0, 0)
    copy = put(win, key, 3)
    win.doc.patch("x", "scene", copy, ["parent"], holder)                     # корень копии стоит, где поставили
    content = json.loads(json.dumps(win.doc.data["prefabs"][key]))
    inner = {entity["source"]["id"]: entity_id for entity_id, entity in win.doc.data["scene"].items()
             if entity.get("source") and prefabs.find(win.doc, entity_id).root == root}
    book_inner = next(key_name for key_name, entity_id in inner.items() if entity_id == book)
    shelf_b_inner = next(key_name for key_name, entity_id in inner.items() if entity_id == shelf_b)
    content["items"][book_inner]["parent"] = shelf_b_inner                    # в образце книга переехала на другую полку
    prefabs.update(win.doc, key, content)
    scene = win.doc.data["scene"]
    for instance_root in (root, copy):
        moved = next(entity_id for entity_id, entity in scene.items()
                     if entity.get("source", {}).get("id") == book_inner and prefabs.find(win.doc, entity_id).root == instance_root)
        assert scene[scene[moved]["parent"]]["source"]["id"] == shelf_b_inner
    assert scene[copy]["parent"] == holder                                    # а корень копии остался на своём месте

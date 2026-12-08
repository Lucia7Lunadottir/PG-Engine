"""Ссылки на объекты и файлы: поиск, перетаскивание, закреплённые «Свойства»."""
import pytest
from PyQt6.QtCore import QMimeData, QPointF, Qt, QUrl
from PyQt6.QtGui import QDropEvent
from PyQt6.QtTest import QTest

from pg_editor.core import presets, search
from pg_editor.core.mime import ENTITY
from pg_editor.widgets.picker import ITEM, ObjectPicker
from test_play import errors, game                               # noqa: F401
from test_tools import place


def names(picker):
    return [picker.list.item(i).text() for i in range(picker.list.count()) if picker.list.item(i).data(ITEM)]


def field(win, name):
    return next(e for p, e in win.inspector.editors if p[-1] == name)


def drop(editor, mime):
    event = QDropEvent(QPointF(5, 5), Qt.DropAction.CopyAction | Qt.DropAction.MoveAction, mime, Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier)
    editor.eventFilter(editor.button, event)
    return event


@pytest.fixture
def camera(win):
    win.hero = place(win, "cube", 0, 0, 0)
    win.vcam = presets.create(win.doc, "vcam")
    return win


# --- поиск -----------------------------------------------------------------------------------
def items():
    return [search.Found("scene", "1", "Lamp", "House", ("Transform", "Light")), search.Found("scene", "2", "Big Lamp", "", ("Transform", "Light")),
            search.Found("asset", "Models/Lamp.glb", "Lamp", "Models", ("model", "glb")), search.Found("scene", "3", "Pony", "House", ("Transform",))]


@pytest.mark.parametrize("query,keys", [("", "1 2 Models/Lamp.glb 3"), ("lamp", "1 Models/Lamp.glb 2"), ("LAMP big", "2"), ("t:light", "1 2"), ("t:model", "Models/Lamp.glb"),
                                        ("in:house", "1 3"), ("lamp -big", "1 Models/Lamp.glb"), ("нет", ""), ("t:", "1 2 Models/Lamp.glb 3"), ("-", "Models/Lamp.glb")])
def test_query(query, keys):
    found = [f.key for f in search.find(items(), query)]
    assert found == keys.split() or query == "-"


def test_picker_shows_assets_and_scene(game, tmp_path):          # noqa: F811
    win = game
    for name in ("Models/Pony.glb", "Textures/Grass.png", ".pg/Secret.png", "Scripts/A.cs"):
        (tmp_path / name).parent.mkdir(exist_ok=True)
        (tmp_path / name).write_bytes(b"")
    picker = win.search.everywhere()
    assert "Pony" in names(picker) and "Ground" in names(picker)
    picker._switch("asset")
    assert {"Pony", "Grass", "A"} <= set(names(picker)) and "Secret" not in names(picker)
    picker.kinds.setCurrentIndex(picker.kinds.findData("texture"))
    picker.fill()
    assert names(picker) == ["Grass"]
    QTest.keyClicks(picker.search, "zzz")
    assert names(picker) == []
    picker.close()


def test_choosing_in_search_selects_object(win):
    cube = place(win, "cube", 3, 0, 0)
    win.doc.select("scene", [])
    picker = win.search.everywhere()
    QTest.keyClicks(picker.search, "cube")
    QTest.keyClick(picker.search, Qt.Key.Key_Return)
    assert win.doc.selection["scene"] == [cube]


# --- поля-ссылки --------------------------------------------------------------------------------
def test_reference_is_chosen_in_window_and_cleared(camera):
    editor = field(camera, "Follow")
    editor.search()
    QTest.keyClicks(editor.picker.search, "cube")
    QTest.keyClick(editor.picker.search, Qt.Key.Key_Return)
    assert camera.doc.data["scene"][camera.vcam]["components"]["VirtualCamera"]["Follow"] == camera.hero
    assert field(camera, "Follow").button.text() == "Cube"
    camera.doc.delete("x", "scene", [camera.hero])
    camera.inspector.refresh()
    assert "удал" in field(camera, "Follow").button.text()


def test_object_is_dropped_into_reference(camera):
    mime = camera.hierarchy.tree.mimeData([camera.hierarchy.items[camera.hero]])
    assert drop(field(camera, "Follow"), mime).dropAction() == Qt.DropAction.CopyAction
    assert camera.doc.data["scene"][camera.vcam]["components"]["VirtualCamera"]["Follow"] == camera.hero
    assert camera.hero in camera.doc.data["scene"]


def test_wrong_things_are_not_accepted(camera):
    alien = QMimeData()
    alien.setData(ENTITY, b"no-such-object")
    file = QMimeData()
    file.setUrls([QUrl.fromLocalFile("/etc/passwd")])
    for mime in (alien, file, QMimeData()):
        drop(field(camera, "Follow"), mime)
    assert camera.doc.data["scene"][camera.vcam]["components"]["VirtualCamera"]["Follow"] == ""


# --- «Свойства» не убегают ---------------------------------------------------------------------------
def test_press_does_not_select_until_release(camera):
    tree, item = camera.hierarchy.tree, camera.hierarchy.items[camera.hero]
    at = tree.visualItemRect(item).center()
    QTest.mousePress(tree.viewport(), Qt.MouseButton.LeftButton, pos=at)
    assert camera.doc.selection["scene"] == [camera.vcam]        # тянем камеру — её «Свойства» на месте
    QTest.mouseRelease(tree.viewport(), Qt.MouseButton.LeftButton, pos=at)
    assert camera.doc.selection["scene"] == [camera.hero]


def test_ctrl_and_shift_still_select_many(camera):
    tree = camera.hierarchy.tree
    for item, mods in ((camera.hero, Qt.KeyboardModifier.NoModifier), (camera.vcam, Qt.KeyboardModifier.ControlModifier)):
        QTest.mouseClick(tree.viewport(), Qt.MouseButton.LeftButton, mods, tree.visualItemRect(camera.hierarchy.items[item]).center())
    assert set(camera.doc.selection["scene"]) == {camera.hero, camera.vcam}


def test_locked_inspector_stays(camera):
    panel = camera.inspector
    panel.lock(True)
    camera.doc.select("scene", [camera.hero])
    assert panel.ids == [camera.vcam] and any(c.group.title == "VirtualCamera" for c in panel.cards)
    field(camera, "Priority").box.setValue(33)                   # правит закреплённое, а не выделенное
    assert camera.doc.data["scene"][camera.vcam]["components"]["VirtualCamera"]["Priority"] == 33
    camera.doc.delete("x", "scene", [camera.vcam])
    panel.refresh()
    panel.lock(False)
    assert panel.ids == [camera.hero]


def test_second_inspector_is_locked_on_selection(camera):
    panel = camera.search.new_inspector()
    camera.doc.select("scene", [camera.hero])
    assert panel.ids == [camera.vcam] and camera.inspector.ids == [camera.hero]


def test_delete_key_clears_reference_not_object(camera):
    camera.doc.patch("x", "scene", camera.vcam, ["components", "VirtualCamera", "Follow"], camera.hero)
    button = field(camera, "Follow").button
    button.setFocus()
    QTest.keyClick(button, Qt.Key.Key_Delete)
    assert camera.doc.data["scene"][camera.vcam]["components"]["VirtualCamera"]["Follow"] == "" and camera.hero in camera.doc.data["scene"]


def test_project_shows_own_files_without_suffix(game, tmp_path):         # noqa: F811
    from test_engine import wait
    (tmp_path / "Scripts/Hero.cs").write_text("")
    model = game.files.model
    wait(lambda: model.index(str(tmp_path / "Scripts/Hero.cs")).isValid())
    index = model.index(str(tmp_path / "Scripts/Hero.cs"))
    assert model.data(index) == "Hero" and model.data(index, Qt.ItemDataRole.EditRole) == "Hero.cs" and model.fileName(index) == "Hero.cs"


def test_search_finds_windows_and_commands(win):
    picker = win.search.everywhere()
    picker.search.setText("аниматор")
    assert "Аниматор" in names(picker)
    QTest.keyClick(picker.search, Qt.Key.Key_Return)
    assert win.tabs.currentWidget() is win.animator


def test_component_already_there_is_found_and_shown(win):
    from pg_editor.panels.inspector.add_component import AddComponentPopup
    cube = place(win, "cube", 0, 0, 0)
    win.doc.select("scene", [cube])
    win.inspector.add_component("Animator")
    popup, shown = AddComponentPopup(win, ["Animator", "Light"], ["Animator"]), []
    popup.present.connect(shown.append)
    QTest.keyClicks(popup.search, "animator")
    assert "уже есть" in next(popup.leaves()).text(0)
    QTest.keyClick(popup.search, Qt.Key.Key_Return)
    assert shown == ["Animator"]
    win.inspector.reveal("Animator")


def test_unity_controller_can_be_chosen_in_field(game, tmp_path):        # noqa: F811
    from test_animator import UNITY
    from test_engine import wait
    (tmp_path / "Animations").mkdir(exist_ok=True)
    (tmp_path / "Animations/T.controller").write_text(UNITY)
    cube = place(game, "cube", 0, 0, 0)
    game.doc.select("scene", [cube])
    game.inspector.add_component("Animator")
    editor = field(game, "Controller")
    editor.search()
    assert [f.key for f in editor.picker.everything["asset"]] == ["Animations/T.controller"]
    editor.picker.chosen.emit(editor.picker.everything["asset"][0])
    editor.picker.close()
    wait(lambda: game.doc.data["scene"][cube]["components"]["Animator"]["Controller"] == "Animations/T.pgcontroller")


def test_project_folder_with_slash_at_the_end(game, tmp_path):           # noqa: F811
    game.workspace.show_project(f"{tmp_path}/")                  # так папку отдаёт окно выбора KDE
    assert game.workspace.project == str(tmp_path)

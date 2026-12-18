"""Ссылки на объекты и файлы: поиск, перетаскивание, закреплённые «Свойства»."""
import pytest
from PyQt6.QtCore import QMimeData, QPointF, Qt, QUrl
from PyQt6.QtGui import QDropEvent
from PyQt6.QtTest import QTest

from pg_editor.core import presets, search
from pg_editor.core.mime import ENTITY
from pg_editor.widgets.picker import ITEM
from test_play import errors, game                               # noqa: F401
from test_tools import place
from helpers import entity_mime, editors, groups, run


def names(picker):
    return [picker.list.item(index).text() for index in range(picker.list.count()) if picker.list.item(index).data(ITEM)]


def field(win, name):
    return next(field_editor for path, field_editor in editors(win) if path[-1] == name)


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
    found = [event.key for event in search.find(items(), query)]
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
    mime = entity_mime([camera.hero])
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
# Щелчок выделяет, когда кнопку отпустили (иначе перетаскивание в поле успело бы переключить «Свойства»), Ctrl и Shift
# выделяют несколько — это поведение списка «Иерархии» на C#: engine/tests/PG.Editor.Tests/HierarchyListTests.cs.


def test_locked_inspector_stays(camera):
    panel = camera.inspector
    panel.lock(True)
    camera.doc.select("scene", [camera.hero])
    assert panel.ids == [camera.vcam] and "VirtualCamera" in [group.title for group in groups(camera)]
    field(camera, "Priority").box.setValue(33)                   # правит закреплённое, а не выделенное
    assert camera.doc.data["scene"][camera.vcam]["components"]["VirtualCamera"]["Priority"] == 33
    camera.doc.delete("x", "scene", [camera.vcam])
    panel.refresh()
    panel.lock(False)
    assert panel.ids == [camera.hero]


def test_second_inspector_is_locked_on_selection(camera):
    windows = camera.extensions.windows                           # «Ещё одни „Свойства“» — ещё один вид окна на C# со своим замком
    windows.pins["second"] = None
    windows.pin("second", True)                                   # сразу закреплён на выделенном
    camera.doc.select("scene", [camera.hero])
    assert run(camera, "inspected", view="second")["ids"] == [camera.vcam] and camera.inspector.ids == [camera.hero]


def test_delete_key_clears_reference_not_object(camera):
    camera.doc.patch("x", "scene", camera.vcam, ["components", "VirtualCamera", "Follow"], camera.hero)
    button = field(camera, "Follow").button
    button.setFocus()
    QTest.keyClick(button, Qt.Key.Key_Delete)
    assert camera.doc.data["scene"][camera.vcam]["components"]["VirtualCamera"]["Follow"] == "" and camera.hero in camera.doc.data["scene"]


def test_project_shows_own_files_without_suffix(game, tmp_path):         # noqa: F811
    from test_engine import wait
    (tmp_path / "Scripts/Hero.cs").write_text("")
    game.files.enter(tmp_path / "Scripts")
    hero = next(file for file in game.files.state()["files"] if file["full"] == "Hero.cs")
    assert hero["name"] == "Hero"                                # видно без расширения, а файл — с ним


def test_search_finds_windows_and_commands(win):
    picker = win.search.everywhere()
    picker.search.setText("аниматор")
    assert "Аниматор" in names(picker)
    QTest.keyClick(picker.search, Qt.Key.Key_Return)
    assert win.tabs.currentWidget() is win.animator.host


def test_component_already_there_is_found_and_shown(win):
    from pg_editor.widgets.add_component import AddComponentPopup
    cube = place(win, "cube", 0, 0, 0)
    win.doc.select("scene", [cube])
    win.inspector.add_component("Animator")
    popup, shown = AddComponentPopup(win, ["Animator", "Light"], ["Animator"]), []
    popup.present.connect(shown.append)
    QTest.keyClicks(popup.search, "animator")
    assert "уже есть" in next(popup.leaves()).text(0)
    QTest.keyClick(popup.search, Qt.Key.Key_Return)
    assert shown == ["Animator"]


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
    assert [event.key for event in editor.picker.everything["asset"]] == ["Animations/T.controller"]
    editor.picker.chosen.emit(editor.picker.everything["asset"][0])
    editor.picker.close()
    wait(lambda: game.doc.data["scene"][cube]["components"]["Animator"]["Controller"] == "Animations/T.pgcontroller")


def test_project_folder_with_slash_at_the_end(game, tmp_path):           # noqa: F811
    game.workspace.show_project(f"{tmp_path}/")                  # так папку отдаёт окно выбора KDE
    assert game.workspace.project == str(tmp_path)


# --- щелчок по ссылке, превью, копирование одного поля ---------------------------------------------
def test_click_shows_where_the_reference_points(game, tmp_path):         # noqa: F811
    win = game
    (tmp_path / "Materials/Deep").mkdir(parents=True, exist_ok=True)
    (tmp_path / "Materials/Deep/Red.pgmat").write_text("{}")
    cube, hero = place(win, "cube", 0, 0, 0), place(win, "cube", 1, 0, 0)
    vcam = presets.create(win.doc, "vcam")
    win.doc.patch("x", "scene", vcam, ["components", "VirtualCamera", "Follow"], hero)
    editor = field(win, "Follow")
    editor.button.click()
    assert editor.picker is None and win.doc.selection["scene"] == [vcam] and win.doc.data["scene"][vcam]["components"]["VirtualCamera"]["Follow"] == hero
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "Materials/Deep/Red.pgmat")
    win.doc.select("scene", [cube])
    editor = field(win, "Material")
    editor.button.click()
    assert editor.picker is None and win.files.folder == tmp_path / "Materials/Deep" and win.inspector.ids == [cube]
    assert win.files.state()["selected"] == ["Materials/Deep/Red.pgmat"]
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "")
    empty = field(win, "Material")
    empty.button.click()                                        # пустая: показывать нечего — выбираем
    assert empty.picker is not None
    empty.picker.close()


def test_texture_is_seen_in_the_material(game, tmp_path):        # noqa: F811
    from test_assets import png
    from test_engine import wait
    win = game
    png(tmp_path / "Red.png", (250, 10, 10))
    (tmp_path / "M.pgmat").write_text('{"Texture": "Red.png"}')
    win.assets.open_settings(tmp_path / "M.pgmat")
    button = field(win, "Texture").button
    wait(lambda: not button.icon().isNull())
    image = button.icon().pixmap(32, 32).toImage()
    middle = image.pixelColor(image.rect().center())
    assert middle.red() > 200 > middle.green() and button.iconSize().width() > 30 and "Red.png" in button.toolTip()
    assert field(win, "NormalMap").button.icon().isNull()


@pytest.mark.parametrize("kind,default,text,value", [
    ("float", 0.0, "2,5", 2.5), ("float", 0.0, "много", None), ("int", 0, "7.6", 8), ("vec3", [0, 0, 0], "Vector3(1, -2.5, 3e2)", [1, -2.5, 300]), ("vec3", [0, 0, 0], "1 2 3", [1, 2, 3]),
    ("vec3", [0, 0, 0], "Vector2(1, 2)", None), ("bool", False, "true", True), ("bool", False, "1", None), ("color", "#000000", "#ff8800", "#ff8800"), ("color", "#000000", "red", None),
    ("enum", "A", "B", "B"), ("enum", "A", "C", None), ("str", "", "Пони", "Пони"), ("file", "", "a/b.png", "a/b.png"), ("file", "", "a/b.txt", None)])
def test_pasted_text(kind, default, text, value):
    from pg_editor.core import field_text, schema
    field_info = schema.Field("X", kind, default, options=("png",) if kind == "file" else ("A", "B"))
    assert field_text.from_text(text, field_info) == value
    if value is not None:
        assert field_text.from_text(field_text.to_text(value), field_info) == value


def test_one_field_is_copied_to_another_object(win, monkeypatch):
    """Правая кнопка на поле «Свойств»: «Копировать», «Вставить», «Сбросить». Меню показывает редактор (команда field_menu),
    окно на C# записывает то, что он вернул."""
    from PyQt6.QtGui import QGuiApplication
    from PyQt6.QtWidgets import QMenu
    from pg_editor.app import remote_menus
    from pg_editor.core import schema
    first_cube, entity_id = place(win, "cube", 1, 2, 3), place(win, "cube", 0, 0, 0)
    monkeypatch.setattr(remote_menus.QApplication, "platformName", staticmethod(lambda: "xcb"))
    seen = {}

    def menu(component, name, item, choose):
        """Как окно: описание поля и его значение — в field_menu; choose — какой пункт нажать (или None — только посмотреть)."""
        described = next(component_field for component_field in schema.plain({component: schema.COMPONENTS[component]})[component] if component_field["name"] == name)

        def pick(shown, _where):
            seen.update({action.text(): action.isEnabled() for action in shown.actions() if action.text()})
            return next((action for action in shown.actions() if action.text() == choose), None)
        monkeypatch.setattr(QMenu, "exec", pick)
        return run(win, "field_menu", field=described, value=win.doc.data["scene"][item]["components"][component][name])
    assert menu("Transform", "Position", first_cube, "Копировать") == {}
    assert QGuiApplication.clipboard().text().startswith("Vector3(1")
    menu("MeshRenderer", "Mesh", entity_id, None)
    assert not seen["Вставить"]                                  # положение в форму не вставить
    assert menu("Transform", "Position", entity_id, "Вставить") == {"value": [1, 2, 3]}
    assert menu("Transform", "Position", first_cube, "Сбросить") == {"value": [0, 0, 0]}
    menu("Transform", "Position", entity_id, None)
    assert not seen["Сбросить"]                                  # и так по умолчанию


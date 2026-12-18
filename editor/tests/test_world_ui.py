from PyQt6.QtCore import QMimeData, Qt
from PyQt6.QtWidgets import QApplication

from pg_editor.core import presets, schema
from pg_editor.core.mime import ENTITY
from pg_editor.kit import tr
from test_prefabs import project  # noqa: F401
from test_tools import place
from helpers import entity_mime, run, shown_fields


def shown(win):
    """Имена видимых полей в «Свойствах»."""
    return shown_fields(win)


def test_light_shows_only_useful_fields(win):
    entity_id = presets.create(win.doc, "light")
    assert "Range" not in shown(win) and "Angle" not in shown(win)
    win.doc.patch("x", "scene", entity_id, ["components", "Light", "Type"], "Point")
    assert "Range" in shown(win) and "Angle" not in shown(win)
    win.doc.patch("x", "scene", entity_id, ["components", "Light", "Type"], "Spot")
    assert {"Range", "Angle", "Softness"} <= shown(win)
    assert "GodRays" not in shown(win)                  # лучи — это туман (VolumetricFog), а не отдельный эффект света
    fog = presets.create(win.doc, "fog")
    assert "RaysStrength" in shown(win)
    win.doc.patch("x", "scene", fog, ["components", "VolumetricFog", "LightRays"], False)
    assert "RaysStrength" not in shown(win)


def test_environment_menu_finds_or_creates(win):
    count = len(win.doc.data["scene"])
    win.show_environment("sky")
    assert len(win.doc.data["scene"]) == count                      # небо уже было
    assert "Sky" in win.doc.data["scene"][win.doc.selection["scene"][0]]["components"]
    for _ in range(2):
        win.show_environment("post")
    assert len(win.doc.data["scene"]) == count + 1


def test_sky_button_changes_colors_in_one_undo(win):
    win.show_environment("sky")
    entity_id, count = win.doc.selection["scene"][0], win.doc.undo.count()
    from pg_editor.core import schema
    sunset = schema.COMPONENT_PRESETS["Sky"]["sunset"]           # кнопка «Закат» в «Свойствах»: несколько полей разом
    run(win, "set_fields", id=entity_id, component="Sky", values=sunset)
    assert win.doc.data["scene"][entity_id]["components"]["Sky"]["HorizonColor"] == "#ff9d5c" and win.doc.undo.count() == count + 1
    win.doc.undo.undo()
    assert win.doc.data["scene"][entity_id]["components"]["Sky"]["HorizonColor"] == "#cfe4f5"


def test_ready_sets_are_valid():
    for component, ready in schema.COMPONENT_PRESETS.items():
        fields = {field.name for field in schema.COMPONENTS[component]}
        for values in ready.values():
            assert set(values) <= fields and schema.fill(dict(values), schema.COMPONENTS[component]).items() >= values.items()


def test_gizmos_draw_for_every_light_and_camera(win):
    for kind in ("Directional", "Point", "Spot"):
        entity_id = place(win, "light", 1, 2, 1)
        win.doc.patch("x", "scene", entity_id, ["components", "Light", "Type"], kind)
        empty = win.viewport.grab().toImage()
        win.doc.select("scene", [])
        assert win.viewport.grab().toImage() != empty            # выделенный виден иначе
    win.viewport.camera.target = win.viewport.camera.position()  # камера внутри значков
    win.viewport.grab()


def test_drag_object_to_project_makes_prefab(project):          # noqa: F811
    win = project
    cube = place(win, "cube", 0, .5, 0)
    win.doc.select("scene", [cube])
    assert entity_mime([cube]).hasFormat(ENTITY)
    run(win, "project_drop_entities", ids=[cube])                # так окно «Проект» говорит: в него бросили объект сцены
    QApplication.processEvents()
    assert win.doc.data["scene"][cube]["source"]["prefab"] == "Prefabs/Cube.pgprefab"
    empty = QMimeData()         # событие данные не хранит: держим сами
    from PyQt6.QtCore import QPoint
    from PyQt6.QtGui import QDragEnterEvent
    from pg_editor.panels.extensions.view import ExtensionView
    view = ExtensionView()                                       # окно на C# («Проект»): чужое, без объектов и файлов, не берёт
    foreign = QDragEnterEvent(QPoint(5, 5), Qt.DropAction.CopyAction, empty, Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier)
    foreign.ignore()
    view.dragEnterEvent(foreign)
    assert not foreign.isAccepted()


def test_project_files_for_code_hints(project, tmp_path):       # noqa: F811
    for name in ("Game.csproj", "Game.slnx", ".pg/Engine.props"):
        assert (tmp_path / name).exists()

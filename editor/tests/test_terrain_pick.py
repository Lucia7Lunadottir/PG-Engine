"""Её 14.12: щелчок по Terrain в сцене ничего не выделял — луч видел только объекты с MeshRenderer."""
from PyQt6.QtGui import QVector3D

from pg_editor.core import picking, presets
from pg_editor.core.document import Document


def scene_with_land():
    doc = Document()
    land = presets.create(doc, "terrain")
    return doc, land


def test_click_on_the_ground_hits_the_terrain():
    doc, land = scene_with_land()
    scene = doc.data["scene"]
    down = QVector3D(.3, -1, .2)
    assert picking.cast(scene, QVector3D(5, 30, 5), down) is None          # тела у земли нет — старый луч проходил насквозь
    hit = picking.nearest(scene, QVector3D(5, 30, 5), down)
    assert hit is not None and hit.item_id == land
    assert abs(hit.point.y()) < 1.0                                        # новая земля плоская: попали у нуля


def test_ray_past_the_edge_and_up_misses():
    doc, _land = scene_with_land()
    scene = doc.data["scene"]
    assert picking.nearest(scene, QVector3D(900, 30, 900), QVector3D(0, -1, 0)) is None       # за краем земли
    assert picking.nearest(scene, QVector3D(5, 30, 5), QVector3D(0, 1, 0)) is None             # в небо


def test_object_in_front_of_the_ground_wins():
    doc, land = scene_with_land()
    cube = presets.create(doc, "cube")
    doc.patch("move", "scene", cube, ["components", "Transform", "Position"], [0.0, 3.0, 0.0])
    scene = doc.data["scene"]
    assert picking.nearest(scene, QVector3D(0, 30, 0), QVector3D(0, -1, 0)).item_id == cube    # куб над землёй — он ближе
    assert picking.nearest(scene, QVector3D(20, 30, 20), QVector3D(0, -1, 0)).item_id == land  # рядом с кубом — земля


def test_click_in_the_scene_view_selects_the_terrain(win):
    """Её путь: инструмент «Выделение», щелчок мышью по земле в окне сцены."""
    from PyQt6.QtTest import QTest
    from helpers import LEFT
    from test_tools import place, screen
    land = place(win, "terrain", 0, 2, 0)                         # выше плоскости «Ground» из новой сцены
    cube = place(win, "cube", 0, 3, 0)
    win.doc.select("scene", [])
    win.scene_page.use("select")
    win.viewport.camera.target = QVector3D(0, 2, 0)
    QTest.mouseClick(win.viewport, LEFT, pos=screen(win, QVector3D(3, 2, 1)).toPoint())       # голая земля в стороне от куба
    assert win.doc.selection["scene"] == [land]
    QTest.mouseClick(win.viewport, LEFT, pos=screen(win, QVector3D(0, 3, 0)).toPoint())       # куб на земле — выделяется куб
    assert win.doc.selection["scene"] == [cube]


def test_thin_thing_lying_on_the_ground_wins():
    """Плоскость в полсантиметра над землёй: щёлкают по ней, а не по земле под ней (точка на земле считается точно)."""
    doc, land = scene_with_land()
    plane = presets.create(doc, "plane")
    doc.patch("move", "scene", plane, ["components", "Transform", "Position"], [0.0, 0.005, 0.0])
    scene = doc.data["scene"]
    for eye in (QVector3D(6, 6, 9), QVector3D(40, 3, 55), QVector3D(1, 80, 1)):
        hit = picking.nearest(scene, eye, QVector3D(0.5, 0.005, 0.5) - eye)
        assert hit.item_id == plane, eye

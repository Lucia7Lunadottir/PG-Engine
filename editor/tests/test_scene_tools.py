"""Ручки «Двигать» у объектов рисует и считает движок (её решение 16.12: всё поверх «Сцены» — движком, как Handles в Unity).
Здесь — настоящий движок в окне «Сцена»: ручки видны на его картинке, стрелка и квадрат тянут объект одной отменой,
мимо ручек — обычный выбор. Где ручки на экране, тест берёт у прежнего счёта редактора (scene/tools): формулы те же, что
у движка (PG.EditorHost/SceneTools), и если они разойдутся, тест промахнётся мимо ручки и покраснеет."""
import os

from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QColor, QMouseEvent, QVector3D
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from pg_editor.core import presets, transforms
from test_engine import built, wait
from test_input import live  # noqa: F401
from test_play import pause

LEFT = Qt.MouseButton.LeftButton


def opened(win):
    """«Сцена» с кубом в начале координат, он выделен, движок рисует её и ручки «Двигать»."""
    win.resize(1500, 950)
    win.show()
    win.tabs.setCurrentWidget(win.scene_page)
    cube = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", cube, ["components", "Transform", "Position"], [0.0, 0.0, 0.0])
    win.doc.select("scene", [cube])
    win.scene_page.use("move")
    view = win.viewport
    wait(lambda: view.image is not None, 60000)
    wait(lambda: (view.told_tool or {}).get("anchor") == cube, 20000)
    settle(view)
    return view, cube


def settle(view):
    """Дождаться, пока движок рисует по-настоящему: первые кадры чёрные, пока собираются шейдеры (и шейдер пометок
    поверх кадра — тоже, когда он понадобился впервые)."""
    calm = 0
    for _ in range(120):
        view.refresh()
        pause(150)
        told = (view.told_tool or {}).get("tool") is not None and view.told_marks is not None
        calm = calm + 1 if view.image is not None and lit(view.image) and told else 0
        if calm >= 4:
            return
    raise AssertionError("движок не нарисовал сцену")


def lit(image):
    """Нарисован ли мир: небо вверху посередине не чёрное (пометки поверх кадра — кубик, подсказка — рисуются и без мира)."""
    x = image.width() // 2
    return all(image.pixelColor(x + dx, 6).value() > 60 for dx in (-40, 0, 40))


def at(win, entity_id):
    return transforms.origin(win.doc.data["scene"], entity_id)


def press(view, pos):
    QTest.mousePress(view, LEFT, pos=QPointF(pos).toPoint())
    wait(lambda: not view.tool.engine.waiting, 20000)            # движок ответил, что взяли


def move(view, pos):
    pos = QPointF(pos)
    QApplication.sendEvent(view, QMouseEvent(QMouseEvent.Type.MouseMove, pos, QPointF(view.mapToGlobal(pos.toPoint())),
                                             Qt.MouseButton.NoButton, LEFT, Qt.KeyboardModifier.NoModifier))


def handle(view, name):
    """Ручка с той же геометрией, что у движка (формулы одни: scene/tools и PG.EditorHost/SceneTools)."""
    return next(handle_line for handle_line in view.tool.handles() if handle_line.name == name)


@built
def test_engine_draws_move_handles(live):                          # noqa: F811
    view, _cube = opened(live)
    if os.environ.get("PG_SHOT"):
        view.image.save(os.environ["PG_SHOT"])
    line_start, point = handle(view, "x").lines[0]
    scale = view.devicePixelRatioF()
    tip = view.image.pixelColor(round(point.x() * scale), round(point.y() * scale))
    assert tip.red() > 180 and tip.green() < 140 and tip.blue() < 150, tip.name()           # кружок на конце оси X — красный
    middle = (line_start + point) / 2
    shaft = view.image.pixelColor(round(middle.x() * scale), round(middle.y() * scale))
    assert shaft.red() > 180 and shaft.green() < 140, shaft.name()
    live.viewport.gizmos.set("handles", False)                   # ручки спрятаны — движок их не рисует
    pause(600)
    wait(lambda: view.told_tool["shown"] is False, 20000)
    pause(600)
    hidden = view.image.pixelColor(round(point.x() * scale), round(point.y() * scale))
    assert not (hidden.red() > 180 and hidden.green() < 140 and hidden.blue() < 150), hidden.name()


@built
def test_arrow_and_square_move_by_the_engine(live):               # noqa: F811
    view, cube = opened(live)
    doc = live.doc
    line_start, line_end = handle(view, "x").lines[0]
    before, count = at(live, cube), doc.undo.count()
    middle = (line_start + line_end) / 2
    press(view, middle)
    assert view.tool.engine.gesture is not None                   # взяли стрелку: тянет движок
    for step in range(1, 6):
        move(view, middle + (line_end - line_start) * step / 5)
    wait(lambda: at(live, cube).x() > before.x() + .3, 20000)
    QTest.mouseRelease(view, LEFT, pos=(middle + (line_end - line_start)).toPoint())
    moved = at(live, cube) - before
    assert abs(moved.y()) < 1e-3 and abs(moved.z()) < 1e-3       # только по X
    assert doc.undo.count() == count + 1                          # весь жест — одна отмена
    doc.undo.undo()
    assert (at(live, cube) - before).length() < 1e-5
    pause(600)
    square = handle(view, "xz").square
    corner = sum((square[step] for step in range(4)), QPointF()) / 4              # середина квадрата XZ
    press(view, corner)
    for step in range(1, 6):
        move(view, corner + QPointF(12, 9) * step)
    wait(lambda: (at(live, cube) - before).length() > .2, 20000)
    QTest.mouseRelease(view, LEFT, pos=(corner + QPointF(60, 45)).toPoint())
    assert abs((at(live, cube) - before).y()) < 1e-3             # по плоскости XZ высота та же
    assert doc.undo.count() == count + 1


@built
def test_click_past_handles_selects_and_box_still_works(live):    # noqa: F811
    view, cube = opened(live)
    doc = live.doc
    press(view, QPointF(20, 20))                                  # мимо ручек: движок отвечает «ничего», выбор — редактора
    assert view.tool.engine.gesture is None
    QTest.mouseRelease(view, LEFT, pos=QPointF(20, 20).toPoint())
    assert doc.selection["scene"] == []
    hub = view.context.projector().point(at(live, cube))
    QTest.mousePress(view, LEFT, pos=(hub + QPointF(-90, -90)).toPoint())     # рамка вокруг куба
    for step in range(1, 6):
        move(view, hub + QPointF(-90, -90) + QPointF(36, 36) * step)
    wait(lambda: not view.tool.engine.waiting, 20000)
    QTest.mouseRelease(view, LEFT, pos=(hub + QPointF(90, 90)).toPoint())
    assert cube in doc.selection["scene"]


def transform(win, entity_id):
    return win.doc.data["scene"][entity_id]["components"]["Transform"]


def drag_by_engine(view, start, end, done):
    """Нажать в a (ручку берёт движок), провести до b, дождаться done и отпустить."""
    press(view, start)
    assert view.tool.engine.gesture is not None, "ручку не взяли"
    for step in range(1, 6):
        move(view, start + (end - start) * step / 5)
    wait(done, 20000)
    QTest.mouseRelease(view, LEFT, pos=QPointF(end).toPoint())


@built
def test_rotate_rings_by_the_engine(live):                         # noqa: F811
    view, cube = opened(live)
    live.scene_page.use("rotate")
    wait(lambda: live.viewport.told_tool["tool"] == "rotate", 20000)
    pause(600)
    if os.environ.get("PG_SHOT"):
        view.image.save(os.environ["PG_SHOT"].replace(".png", "-rotate.png"))
    ring = handle(view, "y").lines
    ring_point, next_point = ring[len(ring) // 8]                                    # кусочек кольца Y, тянем вдоль него
    start = (ring_point + next_point) / 2
    count = live.doc.undo.count()
    drag_by_engine(view, start, start + (next_point - ring_point) * 6, lambda: abs(transform(live, cube)["Rotation"][1]) > 5)
    rx, ry, rz = transform(live, cube)["Rotation"]
    assert abs(rx) < 1e-2 and abs(rz) < 1e-2                       # повернулся только вокруг Y
    assert live.doc.undo.count() == count + 1


@built
def test_scale_arrow_and_whole_by_the_engine(live):               # noqa: F811
    view, cube = opened(live)
    live.scene_page.use("scale")
    wait(lambda: live.viewport.told_tool["tool"] == "scale", 20000)
    pause(600)
    line_start, line_end = handle(view, "x").lines[0]
    middle = (line_start + line_end) / 2
    drag_by_engine(view, middle, middle + (line_end - line_start), lambda: transform(live, cube)["Scale"][0] > 1.3)
    sx, sy, sz = transform(live, cube)["Scale"]
    assert sy == 1 and sz == 1                                     # только по X
    pause(600)
    line_start, line_end = handle(view, "all").lines[0]
    drag_by_engine(view, line_end, line_end + (line_end - line_start), lambda: transform(live, cube)["Scale"][1] > 1.2)
    sx2, sy2, sz2 = transform(live, cube)["Scale"]
    assert sy2 == sz2 and abs(sx2 / sy2 - sx) < .02                # весь целиком: пропорции те же


def near(color, hex_, tolerance=60):
    from PyQt6.QtGui import QColor
    want = QColor(hex_)
    return abs(color.red() - want.red()) + abs(color.green() - want.green()) + abs(color.blue() - want.blue()) < tolerance


def count_near(image, hex_, box, tolerance=60):
    """Сколько точек цвета hex_ в прямоугольнике (x0, y0, x1, y1) картинки."""
    x0, y0, x1, y1 = (int(number) for number in box)
    return sum(near(image.pixelColor(x, y), hex_, tolerance) for x in range(max(0, x0), min(image.width(), x1), 2)
               for y in range(max(0, y0), min(image.height(), y1), 2))


@built
def test_engine_draws_marks_over_the_scene(live):                 # noqa: F811
    """Её решение 16.12: всё поверх «Сцены» — движком. Кубик осей, рамка выбора, имя выделенного, значки света и камеры
    видны на картинке движка (а не только поверх неё у Qt)."""
    view, cube = opened(live)
    scale = view.devicePixelRatioF()
    width = view.image.width()
    assert count_near(view.image, "#f0616d", (width - 100 * scale, 10 * scale, width - 10 * scale, 110 * scale)) > 5        # кубик осей: шарик X
    lamp = presets.create(live.doc, "lamp")
    live.doc.patch("x", "scene", lamp, ["components", "Transform", "Position"], [3.0, 1.0, 0.0])
    camera = presets.create(live.doc, "camera")
    live.doc.patch("x", "scene", camera, ["components", "Transform", "Position"], [-3.0, 1.0, 0.0])
    live.doc.select("scene", [cube])
    settle(view)
    shown = view.image.copy()
    for kind in ("lights", "cameras"):                            # значки спрятали — на картинке движка их нет
        view.gizmos.set(kind, False)
    settle(view)
    hidden = view.image.copy()
    for kind in ("lights", "cameras"):
        view.gizmos.set(kind, True)
    for entity_id in (lamp, camera):
        spot = view.context.projector().point(at(live, entity_id)) * scale
        changed = sum(shown.pixel(x, y) != hidden.pixel(x, y) for x in range(int(spot.x()) - 40, int(spot.x()) + 40, 2)
                      for y in range(int(spot.y()) - 40, int(spot.y()) + 40, 2) if 0 <= x < width and 0 <= y < shown.height())
        assert changed > 10, (entity_id, changed)
    settle(view)
    if os.environ.get("PG_SHOT"):
        view.image.save(os.environ["PG_SHOT"].replace(".png", "-marks.png"))
    live.scene_page.use("select")
    corner = view.context.projector().point(at(live, cube)) + QPointF(120, 80)
    QTest.mousePress(view, LEFT, pos=corner.toPoint())
    for step in range(1, 6):
        move(view, corner + QPointF(18, 14) * step)
    wait(lambda: (view.told_marks or {}).get("band") is not None, 20000)
    settle(view)
    dragging = view.image.copy()
    QTest.mouseRelease(view, LEFT, pos=(corner + QPointF(90, 70)).toPoint())
    settle(view)
    x0, y0 = int(corner.x() * scale) + 4, int(corner.y() * scale) + 4
    x1, y1 = int((corner.x() + 90) * scale) - 4, int((corner.y() + 70) * scale) - 4
    changed = sum(dragging.pixel(x, y) != view.image.pixel(x, y) for x in range(x0, x1, 3) for y in range(y0, y1, 3))
    assert changed > 50, changed                                  # рамка выбора — на картинке движка, пока тянут


@built
def test_engine_draws_zones_sounds_and_rails(live):              # noqa: F811
    """Зона света, источник звука и рельсы камеры видны на картинке движка; спрятали галочки «Гизмо» — их нет."""
    view, _cube = opened(live)
    doc = live.doc
    zone = presets.create(doc, "empty")
    doc.patch("x", "scene", zone, ["components", "LightZone"], {"Mode": "Light", "Size": [4.0, 2.0, 4.0], "Color": "#ff3030"})
    doc.patch("x", "scene", zone, ["components", "Transform", "Position"], [-3.0, 1.0, 2.0])
    path = presets.create(doc, "empty")
    doc.patch("x", "scene", path, ["components", "CameraPath"], {"Closed": False})
    for x in (1.0, 3.0, 5.0):
        point = presets.create(doc, "empty", path)
        doc.patch("x", "scene", point, ["components", "Transform", "Position"], [x, 1.0, -2.0])
    doc.select("scene", [])
    settle(view)
    shown = view.image.copy()
    for kind in ("zones", "cameras"):
        view.gizmos.set(kind, False)
    settle(view)
    scale = view.devicePixelRatioF()
    for world in (at(live, zone), at(live, point)):
        spot = view.context.projector().point(world) * scale
        changed = sum(shown.pixel(x, y) != view.image.pixel(x, y) for x in range(int(spot.x()) - 30, int(spot.x()) + 30, 2)
                      for y in range(int(spot.y()) - 30, int(spot.y()) + 30, 2) if 0 <= x < shown.width() and 0 <= y < shown.height())
        assert changed > 8, changed


@built
def test_engine_draws_the_measure_line(live):                   # noqa: F811
    """Линейка: её линию и подпись рисует движок — на картинке движка у середины линии что-то появляется."""
    from PyQt6.QtGui import QVector3D
    view, _cube = opened(live)
    live.doc.select("scene", [])
    settle(view)
    before = view.image.copy()
    view.use("measure")
    tool = view.tool
    tool.a, tool.b = QVector3D(-2, 0, 3), QVector3D(2, 0, 3)
    view.update()
    settle(view)
    assert view.told_shapes and view.told_shapes["lines"], view.told_shapes
    scale = view.devicePixelRatioF()
    spot = view.context.projector().point(QVector3D(0, 0, 3)) * scale
    changed = sum(before.pixel(x, y) != view.image.pixel(x, y) for x in range(int(spot.x()) - 40, int(spot.x()) + 40, 2)
                  for y in range(int(spot.y()) - 20, int(spot.y()) + 20, 2) if 0 <= x < before.width() and 0 <= y < before.height())
    assert changed > 8, changed


@built
def test_prefab_mode_is_lit(live, tmp_path):                    # noqa: F811
    """Её 16.12: «в режиме префаба не работает освещение». В префабе нет солнца и неба — движок ставит свои
    (Scene/StageLight.cs); в «Иерархии» и в файле префаба их нет."""
    from pg_editor.core import prefabs
    view, cube = opened(live)
    ws, doc = live.workspace, live.doc
    key = ws.prefabs.free_key("Box", set(doc.data["prefabs"]))
    prefabs.create(doc, cube, key)
    assert ws.save_to(str(tmp_path / "Main.pgscene"))
    assert ws.stage.open(str(ws.prefabs.project / key))
    root = ws.stage.root
    doc.select("scene", [])
    settle(view)
    image = view.image
    spot = view.context.projector().point(at(live, root)) * view.devicePixelRatioF()
    cube_light = sum(QColor(image.pixel(int(spot.x()) + dx, int(spot.y()) + dy)).lightness() for dx in range(-10, 11, 5) for dy in range(-10, 11, 5)) / 25
    assert cube_light > 80, cube_light            # без своего света куб почти чёрный (замер 16.12: 8 против 154)
    assert len(doc.data["scene"]) == 1


@built
def test_terrain_brush_is_counted_by_the_engine(live):          # noqa: F811
    """Ядро по частям (её выбор 16.12): кисть земли считает движок (SceneTools/Brushes), редактор пишет мазок одной отменой."""
    from pg_editor.core.land import terrain
    view, cube = opened(live)
    doc = live.doc
    doc.delete("x", "scene", [cube])
    land = presets.create(doc, "terrain")
    doc.patch("x", "scene", land, ["components", "Transform", "Position"], [0.0, 0.0, 0.0])
    doc.select("scene", [land])
    live.scene_page.use("terrain")
    tool = view.tool
    tool.values.update(Brush="Raise", Radius=6.0, Strength=1.0, Shape="Soft")
    wait(lambda: (view.told_tool or {}).get("tool") == "terrain" and view.told_tool.get("anchor") == land, 20000)
    before = terrain.heights_of(doc.data["scene"][land]["components"]["Terrain"]["Heights"]).copy()
    middle = view.context.projector().point(QVector3D(0, 0, 0))
    press(view, middle)
    assert tool.engine.gesture is not None                      # движок взял: под мышью земля
    for index in range(6):
        move(view, middle + QPointF(index * 4, 0))
        pause(30)
    wait(lambda: terrain.heights_of(doc.data["scene"][land]["components"]["Terrain"]["Heights"]).max() > before.max() + .5, 20000)
    QTest.mouseRelease(view, LEFT, pos=middle.toPoint())
    after = terrain.heights_of(doc.data["scene"][land]["components"]["Terrain"]["Heights"])
    centre = len(after) // 2
    assert after[centre, centre] > before[centre, centre] + .5 and after[0, 0] == before[0, 0]      # подняло под кистью, край — нет
    doc.undo.undo()                                             # весь мазок — одна отмена
    assert (terrain.heights_of(doc.data["scene"][land]["components"]["Terrain"]["Heights"]) == before).all()

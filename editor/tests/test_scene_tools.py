"""Ручки «Двигать» у объектов рисует и считает движок (её решение 16.12: всё поверх «Сцены» — движком, как Handles в Unity).
Здесь — настоящий движок в окне «Сцена»: ручки видны на его картинке, стрелка и квадрат тянут объект одной отменой,
мимо ручек — обычный выбор. Где ручки на экране, тест берёт у прежнего счёта редактора (scene/tools): формулы те же, что
у движка (PG.EditorHost/SceneTools), и если они разойдутся, тест промахнётся мимо ручки и покраснеет."""
import os

from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QMouseEvent
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from pg_editor.core import presets, transforms as tf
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
    for _ in range(60):                                           # первые кадры чёрные: движок ещё собирает шейдеры
        view.refresh()
        pause(300)
        if lit(view.image):
            break
    pause(600)
    return view, cube


def lit(image):
    """Есть ли в кадре что-то, кроме черноты."""
    return any(image.pixelColor(x, y).value() > 30 for x in range(0, image.width(), 25) for y in range(0, image.height(), 25))


def at(win, i):
    return tf.origin(win.doc.data["scene"], i)


def press(view, pos):
    QTest.mousePress(view, LEFT, pos=QPointF(pos).toPoint())
    wait(lambda: not view.tool.engine.waiting, 20000)            # движок ответил, что взяли


def move(view, pos):
    pos = QPointF(pos)
    QApplication.sendEvent(view, QMouseEvent(QMouseEvent.Type.MouseMove, pos, QPointF(view.mapToGlobal(pos.toPoint())),
                                             Qt.MouseButton.NoButton, LEFT, Qt.KeyboardModifier.NoModifier))


def handle(view, name):
    """Ручка с той же геометрией, что у движка (формулы одни: scene/tools и PG.EditorHost/SceneTools)."""
    return next(h for h in view.tool.handles() if h.name == name)


@built
def test_engine_draws_move_handles(live):                          # noqa: F811
    view, _cube = opened(live)
    if os.environ.get("PG_SHOT"):
        view.image.save(os.environ["PG_SHOT"])
    a, b = handle(view, "x").lines[0]
    scale = view.devicePixelRatioF()
    tip = view.image.pixelColor(round(b.x() * scale), round(b.y() * scale))
    assert tip.red() > 180 and tip.green() < 140 and tip.blue() < 150, tip.name()           # кружок на конце оси X — красный
    middle = (a + b) / 2
    shaft = view.image.pixelColor(round(middle.x() * scale), round(middle.y() * scale))
    assert shaft.red() > 180 and shaft.green() < 140, shaft.name()
    live.viewport.gizmos.set("handles", False)                   # ручки спрятаны — движок их не рисует
    pause(600)
    wait(lambda: view.told_tool["shown"] is False, 20000)
    pause(600)
    hidden = view.image.pixelColor(round(b.x() * scale), round(b.y() * scale))
    assert not (hidden.red() > 180 and hidden.green() < 140 and hidden.blue() < 150), hidden.name()


@built
def test_arrow_and_square_move_by_the_engine(live):               # noqa: F811
    view, cube = opened(live)
    doc = live.doc
    a, b = handle(view, "x").lines[0]
    before, count = at(live, cube), doc.undo.count()
    middle = (a + b) / 2
    press(view, middle)
    assert view.tool.engine.gesture is not None                   # взяли стрелку: тянет движок
    for step in range(1, 6):
        move(view, middle + (b - a) * step / 5)
    wait(lambda: at(live, cube).x() > before.x() + .3, 20000)
    QTest.mouseRelease(view, LEFT, pos=(middle + (b - a)).toPoint())
    moved = at(live, cube) - before
    assert abs(moved.y()) < 1e-3 and abs(moved.z()) < 1e-3       # только по X
    assert doc.undo.count() == count + 1                          # весь жест — одна отмена
    doc.undo.undo()
    assert (at(live, cube) - before).length() < 1e-5
    pause(600)
    square = handle(view, "xz").square
    corner = sum((square[n] for n in range(4)), QPointF()) / 4              # середина квадрата XZ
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


def transform(win, i):
    return win.doc.data["scene"][i]["components"]["Transform"]


def drag_by_engine(view, a, b, done):
    """Нажать в a (ручку берёт движок), провести до b, дождаться done и отпустить."""
    press(view, a)
    assert view.tool.engine.gesture is not None, "ручку не взяли"
    for step in range(1, 6):
        move(view, a + (b - a) * step / 5)
    wait(done, 20000)
    QTest.mouseRelease(view, LEFT, pos=QPointF(b).toPoint())


@built
def test_rotate_rings_by_the_engine(live):                         # noqa: F811
    view, cube = opened(live)
    live.scene_page.use("rotate")
    wait(lambda: live.viewport.told_tool["tool"] == "rotate", 20000)
    pause(600)
    if os.environ.get("PG_SHOT"):
        view.image.save(os.environ["PG_SHOT"].replace(".png", "-rotate.png"))
    ring = handle(view, "y").lines
    a, b = ring[len(ring) // 8]                                    # кусочек кольца Y, тянем вдоль него
    start = (a + b) / 2
    count = live.doc.undo.count()
    drag_by_engine(view, start, start + (b - a) * 6, lambda: abs(transform(live, cube)["Rotation"][1]) > 5)
    rx, ry, rz = transform(live, cube)["Rotation"]
    assert abs(rx) < 1e-2 and abs(rz) < 1e-2                       # повернулся только вокруг Y
    assert live.doc.undo.count() == count + 1


@built
def test_scale_arrow_and_whole_by_the_engine(live):               # noqa: F811
    view, cube = opened(live)
    live.scene_page.use("scale")
    wait(lambda: live.viewport.told_tool["tool"] == "scale", 20000)
    pause(600)
    a, b = handle(view, "x").lines[0]
    middle = (a + b) / 2
    drag_by_engine(view, middle, middle + (b - a), lambda: transform(live, cube)["Scale"][0] > 1.3)
    sx, sy, sz = transform(live, cube)["Scale"]
    assert sy == 1 and sz == 1                                     # только по X
    pause(600)
    a, b = handle(view, "all").lines[0]
    drag_by_engine(view, b, b + (b - a), lambda: transform(live, cube)["Scale"][1] > 1.2)
    sx2, sy2, sz2 = transform(live, cube)["Scale"]
    assert sy2 == sz2 and abs(sx2 / sy2 - sx) < .02                # весь целиком: пропорции те же

"""Поле плиток (Tilemap) и кисть «Плитки»: мазок кладёт плитки в клетки (одна отмена), Ctrl стирает, движок их рисует."""
import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QColor, QImage, QPainter, QVector3D

from helpers import drag
from pg_editor.core import presets
from test_engine import built, wait
from test_input import live                                      # noqa: F401
from test_tools import screen


def _sheet(folder):
    """Лист 2 × 1: плитка 0 красная, плитка 1 синяя."""
    sheet = QImage(64, 32, QImage.Format.Format_ARGB32)
    painter = QPainter(sheet)
    painter.fillRect(0, 0, 32, 32, QColor("#ff0000"))
    painter.fillRect(32, 0, 32, 32, QColor("#0000ff"))
    painter.end()
    sheet.save(str(folder / "Tiles.png"))
    return "Tiles.png"


@pytest.fixture
def field(live, tmp_path):                                      # noqa: F811
    win = live
    win.resize(1200, 800)
    win.show()
    win.tabs.setCurrentWidget(win.scene_page)
    win.viewport.look_from("2d")
    win.viewport.camera.target = QVector3D(2, 0, 0)
    win.viewport.camera.distance = 12
    win.field = presets.create(win.doc, "tilemap")
    for name, value in (("Tileset", _sheet(tmp_path)), ("Columns", 2)):
        win.doc.patch("x", "scene", win.field, ["components", "Tilemap", name], value)
    win.doc.select("scene", [win.field])
    win.scene_page.use("tiles")
    wait(lambda: win.viewport.image is not None and (win.viewport.told_tool or {}).get("anchor") == win.field, 60000)
    return win


def _tiles(win):
    return win.doc.data["scene"][win.field]["components"]["Tilemap"].get("Tiles", "")


def _stroke(win, start, end, keys=Qt.KeyboardModifier.NoModifier):
    before = win.doc.undo.count()
    drag(win.viewport, screen(win, QVector3D(*start)), screen(win, QVector3D(*end)), keys=keys, steps=12)
    wait(lambda: win.doc.undo.count() > before, 20000)
    calm = [None, 0]

    def settled():
        now = _tiles(win)
        calm[1] = calm[1] + 1 if now == calm[0] else 0
        calm[0] = now
        return calm[1] >= 10
    wait(settled, 20000)


def _share(image, test):
    points = [image.pixelColor(x, y) for x in range(0, image.width(), 6) for y in range(0, image.height(), 6)]
    return sum(test(color) for color in points) / max(1, len(points))


def test_brush_lays_tiles_and_ctrl_erases_each_as_one_undo(field):
    win, count = field, field.doc.undo.count()
    win.viewport.tool.values.update(Tile=1)
    win.viewport.update()
    wait(lambda: (win.viewport.told_tool or {}).get("tile") == 1, 20000)
    assert _share(win.viewport.image, lambda c: c.blue() > 150 and c.red() < 90) < .002      # до мазка синего нет (кроме оси Z в углу)
    _stroke(win, (.5, .5, 0), (4.5, .5, 0))
    assert _tiles(win) == "0,0,1;1,0,1;2,0,1;3,0,1;4,0,1;" and win.doc.undo.count() == count + 1
    wait(lambda: win.viewport.image is not None and _share(win.viewport.image, lambda c: c.blue() > 150 and c.red() < 90) > .01, 20000)
    _stroke(win, (1.5, .5, 0), (2.5, .5, 0), keys=Qt.KeyboardModifier.ControlModifier)       # Ctrl — стереть
    assert _tiles(win) == "0,0,1;3,0,1;4,0,1;" and win.doc.undo.count() == count + 2
    win.doc.undo.undo()
    assert _tiles(win) == "0,0,1;1,0,1;2,0,1;3,0,1;4,0,1;"


def _palette(win):
    view = win.extensions.windows.views["builtin:tiles"]
    return view, sorted((draw for draw in view.picture.draws if draw.get("image") and "/tiles/" in draw["image"]), key=lambda draw: draw["box"][0])


@pytest.mark.parametrize("pick", [1, 0])
def test_palette_opens_with_the_tool_and_a_click_picks_the_tile(field, pick):
    """Её 19.12: «как работать с Tilemap, я не поняла». Взяла «Плитки» — открылась «Палитра плиток» с клетками листа
    (красная, синяя). Щёлкнула клетку — ею рисует кисть: поле «Плитка №» и мазок — той же плиткой."""
    win = field
    dialog = win.extensions.windows.dialogs["tiles"]
    assert dialog.isVisible()
    wait(lambda: len(_palette(win)[1]) == 2, 30000)
    view, cells = _palette(win)
    from PyQt6.QtGui import QImage as Picture
    colors = [Picture(cell["image"]).pixelColor(16, 16).name() for cell in cells]
    assert colors == ["#ff0000", "#0000ff"]                      # клетки — куски листа по порядку номеров
    import os
    if os.environ.get("PG_SHOT"):
        dialog.grab().save(os.environ["PG_SHOT"])
    box = cells[pick]["box"]
    for held in (False, True, False):
        view.said.emit({"type": "mouse", "x": box[0] + box[2] / 2, "y": box[1] + box[3] / 2, "held": held})
    wait(lambda: win.viewport.tool.values["Tile"] == pick, 20000)
    wait(lambda: (win.viewport.told_tool or {}).get("tile") == pick, 20000)
    _stroke(win, (.5, .5, 0), (2.5, .5, 0))
    assert _tiles(win) == "".join(f"{x},0,{pick};" for x in range(3))

"""«Редактор спрайтов» (её 19.12: «можно делить на спрайты»): картинку режут сеткой или по прозрачности, рамку спрайта
щёлкают, кладут его в сцену; SpriteRenderer показывает ровно этот кусок (поле Slice), переименование и Ctrl+Z — следом."""
import numpy
import pytest
from PyQt6.QtCore import QRect, Qt
from PyQt6.QtGui import QColor, QImage, QPainter, QVector3D

from helpers import run
from pg_editor.core.assets import sprite_slicing
from test_engine import built, wait
from test_input import live                                      # noqa: F401
from test_play import pause

VIEW = "builtin:sprites"


def test_grid_cuts_left_to_right_top_to_bottom():
    sprites = sprite_slicing.grid("Hero", 64, 32, 4, 2)
    assert [sprite["Name"] for sprite in sprites[:2]] == ["Hero_0", "Hero_1"]
    assert sprites[5]["Position"] == [16, 16] and sprites[5]["Size"] == [16, 16]
    assert len(sprite_slicing.by_cell_size("Hero", 70, 33, 16, 16)) == 8          # остаток справа и снизу — не клетка


def test_transparency_finds_every_shape_in_reading_order():
    alpha = numpy.zeros((40, 60), numpy.uint8)
    for top, bottom, left, right in ((2, 10, 3, 9), (2, 12, 20, 30), (25, 35, 5, 15), (25, 30, 40, 55)):
        alpha[top:bottom, left:right] = 255
    boxes = [(sprite["Position"], sprite["Size"]) for sprite in sprite_slicing.by_transparency("Hero", alpha)]
    assert boxes == [([3, 2], [6, 8]), ([20, 2], [10, 10]), ([5, 25], [10, 10]), ([40, 25], [15, 5])]
    assert sprite_slicing.by_transparency("Hero", numpy.zeros((8, 8), numpy.uint8)) == []


def _sheet(folder):
    """Лист 64 × 32 на прозрачном фоне: слева красный квадрат, справа синий."""
    sheet = QImage(64, 32, QImage.Format.Format_ARGB32)
    sheet.fill(Qt.GlobalColor.transparent)
    painter = QPainter(sheet)
    painter.fillRect(4, 4, 24, 24, QColor("#ff0000"))
    painter.fillRect(36, 4, 24, 24, QColor("#0000ff"))
    painter.end()
    sheet.save(str(folder / "Sheet.png"))
    return "Sheet.png"


def _click(win, view, at):
    for held in (False, True, False):
        view.said.emit({"type": "mouse", "x": at[0], "y": at[1], "held": held})
    wait(lambda: not win.extensions.busy, 20000)


def _button(view, text):
    box = next(draw["box"] for draw in view.picture.draws if draw.get("text") == text)
    return box[0] + box[2] / 2, box[1] + box[3] / 2


def _share(image, test):
    points = [image.pixelColor(x, y) for x in range(0, image.width(), 4) for y in range(0, image.height(), 4)]
    return sum(test(color) for color in points) / max(1, len(points))


def _middle(image):
    """Середина кадра, где спрайт: без кружков осей в углу (там есть и красный, и синий)."""
    return image.copy(QRect(image.width() * 3 // 10, image.height() // 4, image.width() * 2 // 5, image.height() // 2))


def _red(color):
    return color.red() > 150 and color.green() < 90 and color.blue() < 90


def _blue(color):
    return color.blue() > 150 and color.red() < 90 and color.green() < 90


@built
@pytest.mark.parametrize("pick", [0, 1])
def test_slice_pick_a_frame_and_put_it_into_the_scene(live, tmp_path, pick):          # noqa: F811
    win = live
    win.resize(1200, 800)
    win.tabs.setCurrentWidget(win.scene_page)
    win.viewport.look_from("2d")
    win.viewport.camera.target = QVector3D(0, 0, 0)
    win.viewport.camera.distance = 3
    picture = _sheet(tmp_path)
    run(win, "sprites_open", picture=picture)
    view = win.extensions.windows.views[VIEW]
    assert win.extensions.windows.dialogs["sprites"].isVisible()
    wait(lambda: "Нарезать по прозрачности" in [draw.get("text") for draw in view.picture.draws], 30000)
    pause(500)                                                  # окно только что появилось: даём ему разложиться, как человеку
    _click(win, view, _button(view, "Нарезать по прозрачности"))
    sprites = win.doc.data["textures"][picture]["Sprites"]
    assert [(sprite["Name"], sprite["Position"], sprite["Size"]) for sprite in sprites] == [("Sheet_0", [4, 4], [24, 24]), ("Sheet_1", [36, 4], [24, 24])]
    # рамка спрайта — поверх картинки: картинка вписана в окно, место рамки — пиксели × масштаб
    wait(lambda: any((draw.get("image") or "").endswith("Sheet.png") for draw in view.picture.draws), 20000)
    shown = next(draw["box"] for draw in view.picture.draws if (draw.get("image") or "").endswith("Sheet.png"))
    fit = shown[2] / 64
    _click(win, view, (shown[0] + (16 + pick * 32) * fit, shown[1] + 16 * fit))
    wait(lambda: "В сцену" in [draw.get("text") for draw in view.picture.draws], 20000)
    _click(win, view, _button(view, "В сцену"))
    sprite = next(item for item in win.doc.data["scene"].values() if "SpriteRenderer" in item["components"])
    assert sprite["components"]["SpriteRenderer"]["Slice"] == f"Sheet_{pick}" and sprite["name"] == f"Sheet_{pick}"
    win.doc.patch("x", "scene", next(key for key, item in win.doc.data["scene"].items() if "SpriteRenderer" in item["components"]),
                  ["components", "SpriteRenderer", "PixelsPerUnit"], 24)          # спрайт 1 × 1 в мире: крупно в кадре
    shows, hides = (_red, _blue) if pick == 0 else (_blue, _red)
    # без нарезки в кадре был бы весь лист: обе краски по ~25 %. Чужое тут — тень капсулы игрока и квадратик стрелок (~1 %)
    wait(lambda: win.viewport.image is not None and _share(_middle(win.viewport.image), shows) > .15 and _share(_middle(win.viewport.image), hides) < .02, 120000)
    # обратная проверка: без Slice спрайт — весь лист, и вторая краска в кадре есть
    sprite_key = next(key for key, item in win.doc.data["scene"].items() if "SpriteRenderer" in item["components"])
    win.doc.patch("x", "scene", sprite_key, ["components", "SpriteRenderer", "Slice"], "")
    wait(lambda: _share(_middle(win.viewport.image), hides) > .1, 60000)
    win.doc.undo.undo()
    # переименовали в окне — спрайт в сцене идёт следом; Ctrl+Z возвращает старое имя обоим
    win.doc.undo.undo()
    assert run(win, "sprites_rename", name=f"Sheet_{pick}", new_name="Hero")
    assert next(item for item in win.doc.data["scene"].values() if "SpriteRenderer" in item["components"])["components"]["SpriteRenderer"]["Slice"] == "Hero"
    win.doc.undo.undo()
    win.doc.undo.undo()
    assert next(item for item in win.doc.data["scene"].values() if "SpriteRenderer" in item["components"])["components"]["SpriteRenderer"]["Slice"] == f"Sheet_{pick}"
    assert [sprite["Name"] for sprite in win.doc.data["textures"][picture]["Sprites"]] == ["Sheet_0", "Sheet_1"]


@built
def test_slice_field_lists_the_sprites_of_the_picture(live, tmp_path):                    # noqa: F811
    from pg_editor.core import field_choices, presets
    win = live
    picture = _sheet(tmp_path)
    run(win, "sprites_open", picture=picture)
    run(win, "sprites_slice_grid", columns=2, rows=1)
    item = presets.create(win.doc, "sprite")
    win.doc.patch("x", "scene", item, ["components", "SpriteRenderer", "Sprite"], picture)
    assert [value for value, _title in field_choices.choices(win.doc, win.workspace.project, item, "sprite_slice")] == ["", "Sheet_0", "Sheet_1"]
    win.doc.undo.undo()
    win.doc.undo.undo()
    win.doc.undo.undo()
    assert win.doc.data["textures"][picture].get("Sprites") in (None, [])

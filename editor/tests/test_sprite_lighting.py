"""Свет в 2D (её 19.12: «карта нормалей, свет 2д нужны»): освещённый спрайт с картой нормалей — объёмный, лампа сбоку
освещает ту сторону, что к ней повёрнута; без карты обе стороны одинаковые."""
import pytest
from PyQt6.QtCore import QRect
from PyQt6.QtGui import QColor, QImage, QPainter, QVector3D

from pg_editor.core import presets
from test_engine import built, wait
from test_input import live                                      # noqa: F401


def _pictures(folder):
    """Белый квадрат 64 × 64 и его карта нормалей: левая половина смотрит влево, правая — вправо (как крыша домиком)."""
    white = QImage(64, 64, QImage.Format.Format_ARGB32)
    white.fill(QColor("#ffffff"))
    white.save(str(folder / "White.png"))
    bumps = QImage(64, 64, QImage.Format.Format_ARGB32)
    painter = QPainter(bumps)
    painter.fillRect(0, 0, 32, 64, QColor(38, 128, 218))         # нормаль (-0.7, 0, 0.7)
    painter.fillRect(32, 0, 32, 64, QColor(218, 128, 218))       # нормаль (0.7, 0, 0.7)
    painter.end()
    bumps.save(str(folder / "Bumps.png"))


def _brightness(image, left):
    """Средняя яркость левой или правой половины спрайта (он в середине кадра)."""
    width, height = image.width(), image.height()
    box = QRect(width // 2 - width // 10 if left else width // 2 + width // 40, height // 2 - height // 10, width // 13, height // 5)
    part = image.copy(box)
    values = [part.pixelColor(x, y).lightness() for x in range(0, part.width(), 3) for y in range(0, part.height(), 3)]
    return sum(values) / max(1, len(values))


def _scene(win, tmp_path, normal_map, kind):
    _pictures(tmp_path)
    win.resize(1200, 800)
    win.show()
    win.tabs.setCurrentWidget(win.scene_page)
    for key, item in list(win.doc.data["scene"].items()):                 # своя темнота: только наша лампа
        if "Light" in item["components"] or "MeshRenderer" in item["components"]:
            win.doc.edit("x", "scene", {key: None})
    bumps = "Bumps.png" if normal_map else ""
    if kind == "sprite":
        made = presets.create(win.doc, "sprite")
        values = {"Sprite": "White.png", "Lit": True, "NormalMap": bumps, "PixelsPerUnit": 32}
    else:                                                       # поле из одной плитки 2 × 2 с серединой в нуле, как спрайт
        made = presets.create(win.doc, "tilemap")
        win.doc.patch("x", "scene", made, ["components", "Transform", "Position"], [-1, -1, 0])
        values = {"Tileset": "White.png", "Columns": 1, "Rows": 1, "CellSize": [2, 2], "Lit": True, "NormalMap": bumps, "Tiles": "0,0,0;"}
    component = "SpriteRenderer" if kind == "sprite" else "Tilemap"
    for name, value in values.items():
        win.doc.patch("x", "scene", made, ["components", component, name], value)
    lamp = presets.create(win.doc, "lamp")
    win.doc.patch("x", "scene", lamp, ["components", "Transform", "Position"], [-3, 0, 1])
    win.doc.patch("x", "scene", lamp, ["components", "Light", "Intensity"], 4)
    win.doc.select("scene", [])
    win.viewport.look_from("2d")
    win.viewport.camera.target = QVector3D(0, 0, 0)
    win.viewport.camera.distance = 4
    return win


@built
@pytest.mark.parametrize("kind", ["sprite", "tilemap"])
@pytest.mark.parametrize("normal_map", [True, False])
def test_normal_map_turns_the_lit_side_to_the_lamp(live, tmp_path, normal_map, kind):          # noqa: F811
    """Лампа слева. До 19.12 свет её вообще не доставал: лицо спрайта считалось изнанкой (одно небо — яркость ~154)."""
    win = _scene(live, tmp_path, normal_map, kind)

    def settled():
        image = win.viewport.image
        if image is None:
            return False
        left, right = _brightness(image, True), _brightness(image, False)
        # без карты лампа слева светит чуть сильнее на ближнюю половину (~15); с картой дальняя отвёрнута — разница в разы больше
        return left > 190 and (left - right > 60 if normal_map else abs(left - right) < 30)
    wait(settled, 120000)

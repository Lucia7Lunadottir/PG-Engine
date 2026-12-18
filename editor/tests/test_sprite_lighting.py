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


def _lightness_at(win, place):
    """Яркость кадра «Сцены» вокруг точки мира (средняя по квадратику 9 × 9)."""
    from test_tools import screen
    point = screen(win, QVector3D(*place))
    image = win.viewport.image
    values = [image.pixelColor(int(point.x()) + dx, int(point.y()) + dy).lightness() for dx in range(-4, 5, 2) for dy in range(-4, 5, 2)]
    return sum(values) / len(values)


@built
@pytest.mark.parametrize("kind", ["none", "Point", "Spot", "Global"])
def test_light_2d_lights_what_it_should(live, tmp_path, kind):                    # noqa: F811
    """Два белых спрайта с Lit: слева и справа. Точечный свет слева — светлеет только левый; фонарик в середине,
    смотрит вправо — только правый; общий — оба. Без света 2D — оба одинаково (одно небо)."""
    win = live
    _pictures(tmp_path)
    win.resize(1200, 800)
    win.show()
    win.tabs.setCurrentWidget(win.scene_page)
    for key, item in list(win.doc.data["scene"].items()):
        if "Light" in item["components"] or "MeshRenderer" in item["components"]:
            win.doc.edit("x", "scene", {key: None})
    for x in (-3, 3):
        sprite = presets.create(win.doc, "sprite")
        win.doc.patch("x", "scene", sprite, ["components", "Transform", "Position"], [x, 0, 0])
        for name, value in (("Sprite", "White.png"), ("Lit", True), ("PixelsPerUnit", 64)):
            win.doc.patch("x", "scene", sprite, ["components", "SpriteRenderer", name], value)
    if kind != "none":
        light = presets.create(win.doc, {"Point": "light_2d", "Spot": "spot_2d", "Global": "global_light_2d"}[kind])
        win.doc.patch("x", "scene", light, ["components", "Transform", "Position"], [-3 if kind == "Point" else 0, 0, 0])
        win.doc.patch("x", "scene", light, ["components", "Light2D", "Radius"], 2.0 if kind == "Point" else 5.0)
    win.doc.select("scene", [])
    win.viewport.look_from("2d")
    win.viewport.camera.target = QVector3D(0, 0, 0)
    win.viewport.camera.distance = 8

    def settled():
        if win.viewport.image is None:
            return False
        left, right = _lightness_at(win, (-3, 0, 0)), _lightness_at(win, (3, 0, 0))
        settled.seen = (left, right)
        lit = {"none": (False, False), "Point": (True, False), "Spot": (False, True), "Global": (True, True)}[kind]
        return all(value > 100 and (value > 200) == on for value, on in zip((left, right), lit))      # меньше 100 — ещё пустой кадр
    wait(settled, 120000)
    if kind == "Point":
        # поправили поля несколько раз, а потом выключили (Intensity 0): прежние лампы не должны остаться гореть
        for radius in (2.5, 3.0):
            win.doc.patch("x", "scene", light, ["components", "Light2D", "Radius"], radius)
        win.doc.patch("x", "scene", light, ["components", "Light2D", "Intensity"], 0.0)
        wait(lambda: 100 < _lightness_at(win, (-3, 0, 0)) < 170, 60000)

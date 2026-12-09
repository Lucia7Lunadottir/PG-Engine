"""Небо картинкой: шесть сторон, панорама (HDRI), кубическая карта крестом. Куда ни посмотри — та сторона, что нужно."""
import pytest
from PIL import Image
from PyQt6.QtGui import QColor

from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, scene, shoot              # noqa: F401

# сторона → цвет; +X красный, −X зелёный, +Y синий, −Y голубой, +Z жёлтый, −Z пурпурный
COLORS = {"Right": (255, 0, 0), "Left": (0, 255, 0), "Up": (0, 0, 255), "Down": (0, 255, 255), "Front": (255, 255, 0), "Back": (255, 0, 255)}
# куда смотрит камера (yaw, pitch) → какую сторону видно
LOOKS = {(0, 0): "Back", (-90, 0): "Right", (90, 0): "Left", (180, 0): "Front", (0, -89): "Up", (0, 89): "Down"}


def colour(rgb):
    """Какой из шести цветов: по тому, какие каналы яркие."""
    on = tuple(c > 110 for c in rgb)
    return next((side for side, c in COLORS.items() if tuple(v > 0 for v in c) == on), None)


def six(folder):
    for side, c in COLORS.items():
        Image.new("RGB", (16, 16), c).save(folder / f"{side}.png")
    return {"Type": "SixSides", **{side: f"{side}.png" for side in COLORS}}


def panorama(folder):
    """Ширина — по кругу: середина смотрит в −Z, четверть вправо — в +X. Верх и низ — небо и земля."""
    image = Image.new("RGB", (64, 32))
    for x in range(64):
        u = (x + .5) / 64
        side = "Front" if u < .125 or u >= .875 else "Left" if u < .375 else "Back" if u < .625 else "Right"
        for y in range(32):
            image.putpixel((x, y), COLORS["Up" if y < 4 else "Down" if y >= 28 else side])
    image.save(folder / "pano.png")
    return {"Type": "Panorama", "Panorama": "pano.png"}


def cross(folder):
    """Крест 4×3: верх над второй клеткой, низ под ней; в середине −X +Z +X −Z."""
    image, s = Image.new("RGB", (64, 48)), 16
    for side, (cx, cy) in {"Up": (1, 0), "Left": (0, 1), "Front": (1, 1), "Right": (2, 1), "Back": (3, 1), "Down": (1, 2)}.items():
        image.paste(COLORS[side], (cx * s, cy * s, cx * s + s, cy * s + s))
    image.save(folder / "cube.png")
    return {"Type": "Cubemap", "Cubemap": "cube.png"}


@built
@pytest.mark.parametrize("make", [six, panorama, cross])
def test_sky_picture_faces_the_right_way(real, tmp_path, make):     # noqa: F811
    sky = make(tmp_path)
    real.project = str(tmp_path)
    world = scene(("sky", [0] * 3, [0] * 3, [1] * 3))
    world["scene"]["0"]["components"]["Sky"].update(sky)
    real.doc.reset(world)
    camera = OrbitCamera()
    seen = {}
    for (yaw, pitch), side in LOOKS.items():
        camera.yaw, camera.pitch = float(yaw), float(pitch)
        c = QColor(shoot(real, camera).pixel(200, 150))
        seen[side] = colour((c.red(), c.green(), c.blue()))
    if make is panorama:                   # у панорамы полюса — полоски, по центру кадра их не разобрать точно
        seen.pop("Up"), seen.pop("Down")
    assert all(seen[side] == side for side in seen), seen


@built
def test_sky_picture_lights_the_scene(real, tmp_path):          # noqa: F811
    """Рассеянный свет — из картинки: под красным небом белый куб красноватый."""
    Image.new("RGB", (32, 16), (255, 40, 40)).save(tmp_path / "red.png")
    real.project = str(tmp_path)
    world = scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", [0, 1, 0], [0] * 3, [2, 2, 2]))
    world["scene"]["0"]["components"]["Sky"].update(Type="Panorama", Panorama="red.png")
    world["scene"]["1"]["components"]["MeshRenderer"]["Color"] = "#ffffff"
    real.doc.reset(world)
    c = QColor(shoot(real, OrbitCamera(), 8).pixel(200, 150))
    assert c.red() > c.green() + 30 and c.red() > c.blue() + 30, c.getRgb()


def hdr(path, width, height, rgb):
    """Файл Radiance .hdr одного цвета (яркость может быть больше 1): без сжатия, как разрешает формат."""
    import math
    r, g, b = rgb
    top = max(r, g, b)
    exponent = math.frexp(top)[1]
    scale = 256 / 2 ** exponent
    pixel = bytes([int(r * scale), int(g * scale), int(b * scale), exponent + 128])
    path.write_bytes(f"#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y {height} +X {width}\n".encode() + pixel * (width * height))


@built
def test_hdri_panorama(real, tmp_path):                         # noqa: F811
    hdr(tmp_path / "sky.hdr", 8, 4, (.1, .3, 3.0))                # синее и ярче белого: HDR
    real.project = str(tmp_path)
    world = scene(("sky", [0] * 3, [0] * 3, [1] * 3))
    world["scene"]["0"]["components"]["Sky"].update(Type="Panorama", Panorama="sky.hdr")
    real.doc.reset(world)
    camera = OrbitCamera()
    camera.pitch = 0.0
    c = QColor(shoot(real, camera).pixel(200, 150))
    assert c.blue() > 200 and c.blue() > c.red() + 80, c.getRgb()

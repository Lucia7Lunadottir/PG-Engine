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
    on = tuple(channel > 110 for channel in rgb)
    return next((side for side, value in COLORS.items() if tuple(channel > 0 for channel in value) == on), None)


def six(folder):
    for side, value in COLORS.items():
        Image.new("RGB", (16, 16), value).save(folder / f"{side}.png")
    return {"Type": "SixSides", **{side: f"{side}.png" for side in COLORS}}


def panorama(folder):
    """Ширина — по кругу: середина смотрит в −Z, четверть вправо — в +X. Верх и низ — небо и земля."""
    image = Image.new("RGB", (64, 32))
    for x in range(64):
        across = (x + .5) / 64
        side = "Front" if across < .125 or across >= .875 else "Left" if across < .375 else "Back" if across < .625 else "Right"
        for y in range(32):
            image.putpixel((x, y), COLORS["Up" if y < 4 else "Down" if y >= 28 else side])
    image.save(folder / "pano.png")
    return {"Type": "Panorama", "Panorama": "pano.png"}


def cross(folder):
    """Крест 4×3: верх над второй клеткой, низ под ней; в середине −X +Z +X −Z."""
    image, cell_size = Image.new("RGB", (64, 48)), 16
    for side, (cx, cy) in {"Up": (1, 0), "Left": (0, 1), "Front": (1, 1), "Right": (2, 1), "Back": (3, 1), "Down": (1, 2)}.items():
        image.paste(COLORS[side], (cx * cell_size, cy * cell_size, cx * cell_size + cell_size, cy * cell_size + cell_size))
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
        color = QColor(shoot(real, camera).pixel(200, 150))
        seen[side] = colour((color.red(), color.green(), color.blue()))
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
    color = QColor(shoot(real, OrbitCamera(), 8).pixel(200, 150))
    assert color.red() > color.green() + 30 and color.red() > color.blue() + 30, color.getRgb()


def hdr(path, width, height, rgb):
    """Файл Radiance .hdr одного цвета (яркость может быть больше 1): без сжатия, как разрешает формат."""
    import math
    red, green, blue = rgb
    top = max(red, green, blue)
    exponent = math.frexp(top)[1]
    scale = 256 / 2 ** exponent
    pixel = bytes([int(red * scale), int(green * scale), int(blue * scale), exponent + 128])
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
    color = QColor(shoot(real, camera).pixel(200, 150))
    assert color.blue() > 200 and color.blue() > color.red() + 80, color.getRgb()

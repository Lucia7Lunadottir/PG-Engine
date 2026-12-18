"""Её 11.12: «новые свойства не показывают превью у материалов в MeshRenderer» — мех, контур, шейдер кодом."""
import json

from PyQt6.QtGui import QColor

from pg_editor.widgets import thumbnails


def ball(tmp_path, name, **values):
    path = tmp_path / f"{name}.pgmat"
    path.write_text(json.dumps(values))
    image = thumbnails._ball(path)
    assert not image.isNull()
    return image


def opaque(image, x, y):
    return QColor.fromRgba(image.pixel(x, y)).alpha() > 0         # QColor(число) теряет прозрачность


def test_fur_outline_and_code_shader_show_in_preview(tmp_path):
    plain = ball(tmp_path, "plain", Color="#c08040")
    fur = ball(tmp_path, "fur", Color="#c08040", Style="Fur", FurLength=0.15)
    edge = [(48 + int(47 * cosine), 48 + int(47 * sine)) for cosine, sine in ((1, 0), (0, 1), (-1, 0), (0, -1), (.7, .7), (-.7, .7))]
    assert all(opaque(plain, x, y) for x, y in edge)                     # гладкий шарик — до края
    assert not all(opaque(fur, x, y) for x, y in edge)                    # мех — рваный край
    line = [QColor(fur.pixel(x, 48)).value() for x in range(30, 66)]
    assert max(line) - min(line) > 20                                     # ворс: светлые и тёмные волоски, не гладко
    outline = ball(tmp_path, "outline", Color="#00ff00", Outline=0.03, OutlineColor="#000080")
    rim, middle = QColor(outline.pixel(94, 48)), QColor(outline.pixel(48, 48))
    assert rim.blue() > rim.green() and middle.green() > middle.blue()    # по краю — цвет контура
    (tmp_path / "Water").mkdir()
    (tmp_path / "Water/Water.pgsl").write_text("shader Water { }")
    water = ball(tmp_path, "water", Shader="Water/Water.pgsl", Color="#3060a0")
    assert QColor(water.pixel(48, 60)).blue() > QColor(water.pixel(48, 60)).red()     # шейдер кодом: шарик его цвета, а не пусто

"""Отражения: небо и то, что есть на экране."""
import json

import pytest

from pg_editor.core import presets, schema
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot                       # noqa: F401


def mirror(engine, folder, rough=.05, **post):
    """Красный куб на зеркальном полу."""
    (folder / "M.pgmat").write_text(json.dumps({**schema.defaults(schema.MATERIAL), "Roughness": rough, "Metallic": 1.0}))
    floor, cube, sky, effects = (presets.make(engine.doc, preset) for preset in ("plane", "cube", "sky", "post"))
    floor["components"]["MeshRenderer"]["Material"] = "M.pgmat"
    cube["components"]["MeshRenderer"]["Color"] = "#ff0000"
    cube["components"]["Transform"].update(Position=[0, 1, 0], Scale=[2, 2, 2])
    effects["components"]["PostProcessing"].update(post)
    engine.project = str(folder)
    engine.doc.reset({"scene": {"f": floor, "c": cube, "s": sky, "e": effects}})
    engine.refresh_files()
    return shoot(engine, OrbitCamera(), 8)


def redness(image):
    """Насколько красен пол прямо под кубом."""
    found = [image.pixelColor(x, y) for x in range(180, 221, 4) for y in range(190, 212, 3)]
    return sum(color.red() - color.green() for color in found) / len(found)


@built
@pytest.mark.parametrize("quality", ["Low", "Half", "Full"])
def test_cube_is_reflected_in_the_floor(real, tmp_path, quality):        # noqa: F811
    plain = mirror(real, tmp_path)
    shown = mirror(real, tmp_path, Reflections=quality)
    assert redness(plain) < 10 and redness(shown) > 25
    # в стороне от куба пол, как и раньше, отражает небо
    assert shown.pixelColor(100, 190).lightness() > plain.pixelColor(100, 190).lightness() * .85


@built
def test_floor_reflects_the_sky(real, tmp_path):                 # noqa: F811
    def floor(image):
        return image.pixelColor(100, 190)
    smooth = floor(mirror(real, tmp_path))
    assert smooth.lightness() > 60, smooth.name()                # раньше зеркало без неба было чёрным
    real.doc.patch("x", "scene", "s", ["components", "Sky", "Intensity"], .1)
    assert floor(shoot(real, OrbitCamera(), 4)).lightness() < smooth.lightness() * .7


def edges(image):
    """Самый резкий перепад красного поперёк отражения куба и сколько раз оно начинается заново."""
    row = [image.pixelColor(x, 205).red() - image.pixelColor(x, 205).green() for x in range(100, 300)]
    jumps = [abs(right - left) for left, right in zip(row, row[1:])]
    middle = (max(row) + min(row)) / 2
    return max(jumps), sum(left < middle <= right for left, right in zip(row, row[1:]))


@built
def test_rough_floor_blurs_instead_of_splitting(real, tmp_path):         # noqa: F811
    """Шершавый пол размывает отражение; раньше оно распадалось на несколько копий."""
    sharp, once = edges(mirror(real, tmp_path, .16, Reflections="Full"))
    soft, again = edges(mirror(real, tmp_path, .4, Reflections="Full"))
    assert once == again == 1 and soft < sharp * .6, (sharp, soft, once, again)


@built
@pytest.mark.parametrize("kind", ["graph", "model"])
def test_floor_of_any_kind_reflects_the_cube(real, tmp_path, kind):      # noqa: F811
    """Пол с шейдером или из файла модели отражает так же, как обычная плоскость с теми же числами."""
    from pg_editor.core.assets import shader_files
    from test_resident import red_box
    usual = mirror(real, tmp_path, .25, Reflections="Full")
    parts = {**real.doc.data["scene"]["f"]["components"]}
    if kind == "graph":
        nodes = shader_files.starter()
        for node in nodes.values():
            if node["type"] == "Surface":
                node["values"].update(Metallic=1.0, Roughness=.25)
            elif node["type"] == "Color":
                node["values"]["Color"] = "#ffffff"
        shader_files.save(tmp_path / "S.pgshader", nodes)
        (tmp_path / "G.pgmat").write_text(json.dumps({**schema.defaults(schema.MATERIAL), "Shader": "S.pgshader"}))
        parts["MeshRenderer"] = {**parts["MeshRenderer"], "Material": "G.pgmat"}
    else:
        red_box(tmp_path / "Box.gltf")
        parts["MeshRenderer"] = {**parts["MeshRenderer"], "Model": "Box.gltf"}
        parts["Transform"] = {**parts["Transform"], "Position": [0, -.5, 0], "Scale": [5, .5, 5]}
    real.doc.patch("x", "scene", "f", ["components"], parts)
    real.refresh_files()
    other = shoot(real, OrbitCamera(), 12)
    far = [abs(usual.pixelColor(x, y).lightness() - other.pixelColor(x, y).lightness()) for x in range(120, 280, 5) for y in range(185, 230, 5)]
    assert redness(other) > 20 and sum(far) / len(far) < 6, (redness(other), sum(far) / len(far))

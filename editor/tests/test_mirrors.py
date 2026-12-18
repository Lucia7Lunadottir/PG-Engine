"""Отражения того, чего нет на экране."""
import pytest
from PyQt6.QtGui import QVector3D

from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot                       # noqa: F401


def stage(engine, reflections="Half", rough=0.0, metallic=1.0):
    """Камера смотрит на зеркальную стену; красный куб — у неё за спиной."""
    wall, cube, sky, post = (presets.make(engine.doc, preset) for preset in ("cube", "cube", "sky", "post"))
    wall["components"]["Transform"].update(Position=[0, 0, 0], Scale=[20, 20, 1])
    wall["components"]["MeshRenderer"].update(Color="#ffffff", Metallic=metallic, Roughness=rough)
    cube["components"]["Transform"].update(Position=[3, 0, 20], Scale=[4, 4, 4])
    cube["components"]["MeshRenderer"]["Color"] = "#ff0000"
    post["components"]["PostProcessing"]["Reflections"] = reflections
    engine.doc.reset({"scene": {"w": wall, "c": cube, "s": sky, "p": post}})
    camera = OrbitCamera()
    camera.target, camera.distance, camera.yaw, camera.pitch = QVector3D(0, 0, 0), 12.0, 0.0, 0.0
    return camera


def reds(image):
    return [x for y in range(0, image.height(), 4) for x in range(0, image.width(), 4) if (color := image.pixelColor(x, y)).red() > color.green() + 60]


@built
def test_object_behind_the_camera_is_seen_in_the_wall(real):     # noqa: F811
    camera = stage(real)
    image = shoot(real, camera, 8)
    found = reds(image)
    assert len(found) > 30
    middle = sum(found) / len(found)
    assert middle > 200, middle                                   # куб справа — и в зеркале он справа


@built
@pytest.mark.parametrize("values", [{"reflections": "Off"}, {"rough": .6}, {"metallic": 0.0}])
def test_only_smooth_metal_with_reflections_on(real, values):    # noqa: F811
    camera = stage(real, **values)
    assert not reds(shoot(real, camera, 8))


@built
def test_moves_at_once_and_goes_away(real):                      # noqa: F811
    camera = stage(real)
    before = reds(shoot(real, camera, 8))
    real.doc.patch("x", "scene", "c", ["components", "Transform", "Position"], [-3, 0, 20])
    after = reds(shoot(real, camera, 4))
    assert sum(after) / len(after) < 200 < sum(before) / len(before)
    real.doc.edit("x", "scene", {"c": None})
    assert not reds(shoot(real, camera, 4))


@built
@pytest.mark.parametrize("shift", [-30, 0, 45])
def test_near_things_are_seen_wherever_the_wall_stands(real, shift):     # noqa: F811
    """Куб у самой стены, сбоку от кадра: в зеркале виден его двойник. Стена стоит не в нуле."""
    camera = stage(real)
    for item, z in (("w", 0), ("c", 4)):
        real.doc.patch("x", "scene", item, ["components", "Transform", "Position"], [0 if item == "w" else 9, 0, z + shift])
    real.doc.patch("x", "scene", "w", ["components", "Transform", "Scale"], [40, 20, 1])
    camera.target, camera.distance = QVector3D(0, 0, shift), 10.0
    found = reds(shoot(real, camera, 8))
    # камера в 9,5 м от стены, двойник куба — в 3,5 м за ней и на 9 м правее: за краем кадра сам куб, а двойник в кадре
    assert found and min(found) > 260, found[:5]


@built
def test_ball_reflects_what_is_behind_the_camera(real):          # noqa: F811
    """Металлический шар вместо стены: SSR красный куб за спиной не видит, снимок окружения — видит."""
    camera = stage(real, "Half")
    shape = real.doc.data["scene"]["w"]["components"]
    for path, value in ((["MeshRenderer", "Mesh"], "Sphere"), (["Transform", "Scale"], [8, 8, 8])):
        real.doc.patch("x", "scene", "w", ["components", *path], value)
    assert shape
    seen = reds(shoot(real, camera, 24))
    assert len(seen) > 2 and sum(seen) / len(seen) > 200, len(seen)          # справа — и на шаре справа
    real.doc.patch("x", "scene", "c", ["components", "Transform", "Position"], [-3, 0, 20])
    moved = reds(shoot(real, camera, 24))
    assert len(moved) > 2 and sum(moved) / len(moved) < 200
    real.doc.patch("x", "scene", "p", ["components", "PostProcessing", "Reflections"], "Off")
    assert not reds(shoot(real, camera, 6))


@built
def test_two_mirrors_at_once(real):                              # noqa: F811
    """Угол из двух зеркал: красный куб виден в обоих, а не в одном."""
    camera = stage(real, "Full")
    real.doc.patch("x", "scene", "w", ["components", "Transform", "Rotation"], [0, 35, 0])
    real.doc.patch("x", "scene", "w", ["components", "Transform", "Position"], [-10, 0, 0])
    import copy
    second = copy.deepcopy(real.doc.data["scene"]["w"])
    second["components"]["Transform"].update(Position=[10, 0, 0], Rotation=[0, -35, 0])
    real.doc.edit("x", "scene", {"w2": second})
    real.doc.patch("x", "scene", "c", ["components", "Transform", "Position"], [0, 0, 14])
    both = reds(shoot(real, camera, 12))
    assert any(x < 190 for x in both) and any(x > 210 for x in both), sorted(set(both))


@built
@pytest.mark.parametrize("mesh", ["Cube", "Sphere"])
def test_fog_is_in_the_reflection(real, mesh):                   # noqa: F811
    """Красный туман: без него в зеркале красного нет, с ним дальнее небо в зеркале краснеет сильнее, чем сама близкая стена."""
    camera = stage(real, "Half")
    real.doc.edit("x", "scene", {"c": None})
    real.doc.patch("x", "scene", "w", ["components", "MeshRenderer", "Mesh"], mesh)
    if mesh == "Sphere":
        real.doc.patch("x", "scene", "w", ["components", "Transform", "Scale"], [8, 8, 8])
    clean = shoot(real, camera, 20).pixelColor(200, 150)
    fog = presets.make(real.doc, "fog")
    fog["components"]["VolumetricFog"].update(Color="#ff0000", Density=.02, Start=0.0, LightRays=False)      # здесь только сам туман; лучи — test_fog_rays.py
    real.doc.edit("x", "scene", {"fog": fog})
    shown = shoot(real, camera, 20).pixelColor(200, 150)
    # сама стена в 8–11 метрах: одного тумана перед ней хватило бы на пятую часть красного
    assert clean.red() - clean.green() < 30 and shown.red() - shown.green() > 150, (clean.name(), shown.name())


@built
@pytest.mark.parametrize("probe", [True, False])
def test_reflection_probe_fills_what_is_off_screen(real, probe):    # noqa: F811
    """Полуметаллический шар (сам себе снимка не просит): красный куб за спиной камеры в нём видно только с Reflection Probe."""
    camera = stage(real, "Half")
    for path, value in ((["MeshRenderer", "Mesh"], "Sphere"), (["Transform", "Scale"], [8, 8, 8]),
                        (["MeshRenderer", "Metallic"], 0.45), (["MeshRenderer", "Roughness"], 0.05)):
        real.doc.patch("x", "scene", "w", ["components", *path], value)
    if probe:
        box = presets.make(real.doc, "reflection_probe")
        box["components"]["Transform"]["Position"] = [0, 0, 6]
        box["components"]["ReflectionProbe"] = {"Size": [60, 30, 60]}
        real.doc.reset({"scene": {**real.doc.data["scene"], "r": box}})
    seen = reds(shoot(real, camera, 24))
    assert (len(seen) > 2) if probe else not seen, len(seen)

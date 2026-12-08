"""Запекание света: от кнопки до картинки."""
import pytest
from PyQt6.QtCore import QObject
from PyQt6.QtGui import QColor

from pg_editor.app.baking import BakeActions
from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from test_resident import red_box
from test_play import pause
from test_engine import built, real, shoot, wait                 # noqa: F401


class Space(QObject):
    """Проект и сцена для запекания без окна."""

    def __init__(self, project):
        super().__init__()
        self.project, self.told = str(project), []

    def explain(self, key):
        self.told.append(key)


def room(engine, folder, color, model=False):
    """Белый куб на цветном полу под солнцем. model — пол из файла."""
    floor, cube, sun, sky = (presets.make(engine.doc, p) for p in ("plane", "cube", "light", "sky"))
    floor["components"]["MeshRenderer"]["Color"] = color
    if model:
        red_box(folder / "Box.gltf")
        floor["components"]["MeshRenderer"]["Model"] = "Box.gltf"
        floor["components"]["Transform"].update(Position=[0, -.5, 0], Scale=[5, .5, 5])
    cube["components"]["MeshRenderer"]["Color"] = "#ffffff"
    cube["components"]["Transform"].update(Position=[0, 1.6, 0], Scale=[2, 2, 2])
    sun["components"]["Transform"]["Rotation"] = [-89, 0, 0]
    sky["components"]["Sky"]["Intensity"] = .3
    probes = presets.make(engine.doc, "light_probes")
    probes["components"]["LightProbes"].update(Rays=128, Step=1, Size=[8, 6, 8])
    engine.project = str(folder)
    engine.doc.reset({"scene": {"f": floor, "c": cube, "l": sun, "s": sky, "p": probes}}, str(folder / "Main.pgscene"))


def below(engine):
    """Цвет нижней части боковой грани куба: туда светит пол."""
    camera = OrbitCamera()
    camera.look_from("front")
    image = shoot(engine, camera, 3)
    found = [QColor(image.pixel(x, y)) for x in range(190, 211) for y in range(125, 140)]
    return sum(c.red() for c in found) / len(found), sum(c.green() for c in found) / len(found)


@built
@pytest.mark.parametrize("model", [False, True])
def test_red_floor_reddens_the_cube(real, tmp_path, model):      # noqa: F811
    room(real, tmp_path, "#ff0000", model)
    shoot(real, OrbitCamera())
    plain = below(real)
    status = []
    actions = BakeActions(real.doc, Space(tmp_path), real, status.append)
    actions.bake()
    wait(lambda: real.doc.data["scene"]["p"]["components"]["LightProbes"]["Baked"], 60000)
    assert (tmp_path / "Lighting/Main.pglight").exists() and status[-1] == ""
    baked = below(real)
    assert baked[0] / baked[1] > plain[0] / plain[1] * 1.15, (plain, baked)
    real.doc.undo.undo()                                         # отменили — снова обычный свет
    assert below(real) == pytest.approx(plain, abs=3)


@built
@pytest.mark.parametrize("raw", [b"", b"junk" * 50, b"PGL1" + bytes(60)])
def test_broken_file_means_usual_light(real, tmp_path, raw):     # noqa: F811
    room(real, tmp_path, "#808080")
    plain = below(real)
    (tmp_path / "bad.pglight").write_bytes(raw)
    real.doc.patch("x", "scene", "p", ["components", "LightProbes", "Baked"], "bad.pglight")
    assert below(real) == pytest.approx(plain, abs=3)


def test_needs_a_saved_scene(win):
    told = []
    win.workspace.explain = told.append
    win.baking.bake()
    assert told == ["bake.no_project"] and not any("LightProbes" in e["components"] for e in win.doc.data["scene"].values())


def settle(engine):
    """Подождать, пока живой свет догонит сцену."""
    for _ in range(30):
        pause(50)
        shoot(engine, OrbitCamera(), 1)


@built
@pytest.mark.parametrize("model", [False, True])
def test_live_light_follows_the_scene(real, tmp_path, model):    # noqa: F811
    room(real, tmp_path, "#ff0000", model)
    plain = below(real)
    real.doc.patch("x", "scene", "p", ["components", "LightProbes", "Mode"], "Realtime")
    settle(real)
    red = below(real)
    assert red[0] / red[1] > plain[0] / plain[1] * 1.15, (plain, red)
    if not model:
        real.doc.patch("x", "scene", "f", ["components", "MeshRenderer", "Color"], "#00ff00")       # перекрасили пол — свет позеленел сам
        settle(real)
        settle(real)
        green = below(real)
        assert green[0] / green[1] < plain[0] / plain[1] * .95, (plain, green)
    real.doc.patch("x", "scene", "l", ["components", "Light", "Intensity"], 0.0)                    # погасили солнце
    settle(real)
    settle(real)
    assert sum(below(real)) < sum(red) * .8
    real.doc.edit("x", "scene", {"p": None})
    assert not shoot(real, OrbitCamera(), 3).isNull()

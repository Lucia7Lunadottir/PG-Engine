"""Сторож утечек: сколько бы раз ни меняли сцену, видеопамять не растёт. Stride сам её не возвращает (engine: Freed.cs)."""
import re
import shutil
import subprocess

import pytest

from pg_editor.core import presets, vfx_files
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot, wait                 # noqa: F401
from test_play import errors, game, pause, play                  # noqa: F401

MB = 1 << 20


@pytest.fixture
def used(real):                                                  # noqa: F811
    """Сколько видеопамяти занято сейчас, байт."""
    heard = []
    real.profile.connect(heard.append)

    def measure():
        heard.clear()
        real.send(type="profile", on=True)
        while len(heard) < 2:
            shoot(real, OrbitCamera(), 4)
        return heard[-1]["buffers"] + heard[-1]["textures"]
    return measure


def grows(engine, used, change, times=60):
    """На сколько мегабайт выросла память за вторую половину правок: первая — разгон. Первые сотни кадров Stride заводит себе запас."""
    shoot(engine, OrbitCamera(), 250)
    for n in range(times):
        change(n)
        shoot(engine, OrbitCamera(), 1)
    before = used()
    for n in range(times, times * 2):
        change(n)
        shoot(engine, OrbitCamera(), 1)
    return (used() - before) / MB


def patcher(engine, item, *path):
    return lambda value: engine.doc.patch("x", "scene", item, ["components", *path], value)


@built
def test_sky(real, used):                                        # noqa: F811
    """Смена дня и ночи: каждый кадр новый цвет."""
    real.doc.reset({"scene": {"s": presets.make(real.doc, "sky")}})
    color = patcher(real, "s", "Sky", "TopColor")
    assert grows(real, used, lambda n: color(f"#{n % 256:02x}40{255 - n % 256:02x}")) < 2


@built
@pytest.mark.parametrize("preset, component, field, values", [
    ("particles", "ParticleSystem", "Rate", (50.0, 60.0)), ("particles", "ParticleSystem", "Texture", ("", "x.png")), ("terrain", "Terrain", "Size", (100.0, 101.0)),
    ("light_probes", "LightProbes", "Step", (.5, .6)), ("trees", "Trees", "Sink", (.1, .2))])
def test_editing_a_component(real, used, tmp_path, preset, component, field, values):    # noqa: F811
    real.open_project(tmp_path)
    items = {"i": presets.make(real.doc, preset), "c": presets.make(real.doc, "cube"), "s": presets.make(real.doc, "sky")}
    if preset == "light_probes":
        items["i"]["components"][component].update(Mode="Plasma")
    real.doc.reset({"scene": items})
    change = patcher(real, "i", component, field)
    assert grows(real, used, lambda n: change(values[n % 2])) < 2


@built
def test_editing_an_effect(real, used, tmp_path):                # noqa: F811
    vfx_files.save(tmp_path / "E.pgvfx", nodes := vfx_files.starter())
    real.open_project(tmp_path)
    item = presets.make(real.doc, "vfx")
    item["components"]["VisualEffect"]["Graph"] = "E.pgvfx"
    real.doc.reset({"scene": {"i": item}})
    spawn = next(v for v in nodes.values() if v["type"] == "Spawn")

    def change(n):
        spawn["values"]["Capacity"] = 5000 + n % 2
        real.send(type="vfx", vfx={"E.pgvfx": nodes})
    assert grows(real, used, change) < 2


@built
def test_resizing_the_window(real, used):                        # noqa: F811
    post = presets.make(real.doc, "post")
    post["components"]["PostProcessing"]["Reflections"] = "Full"
    real.doc.reset({"scene": {"p": post, "c": presets.make(real.doc, "cube"), "s": presets.make(real.doc, "sky")}})

    def resize(n):
        shoot(real, OrbitCamera(), 1, w=500 + n % 2 * 100, h=400)
    shoot(real, OrbitCamera(), 250)
    for n in range(60):
        resize(n)
    before = used()
    for n in range(40):
        resize(n)
    assert (used() - before) / MB < 8


def on_card(engine):
    """Сколько мегабайт процесс занимает на самой видеокарте: счётчик Stride не знает о том, что освобождено только на словах."""
    report = subprocess.run(["nvidia-smi"], capture_output=True, text=True).stdout
    found = re.search(rf"\b{engine.process.processId()}\b.*?(\d+)MiB", report)
    return int(found[1]) if found else pytest.skip("видеокарта не говорит, сколько занято")


@built
@pytest.mark.skipif(not shutil.which("nvidia-smi"), reason="только NVIDIA")
@pytest.mark.parametrize("preset", ["sky", "cube"])
def test_the_card_gets_memory_back(real, preset):                # noqa: F811
    real.doc.reset({"scene": {"i": presets.make(real.doc, preset)}})
    shoot(real, OrbitCamera(), 60, w=600, h=400)
    before = on_card(real)
    for n in range(20):                     # больше нельзя: с утечкой кончилась бы память всего компьютера
        shoot(real, OrbitCamera(), 1, w=600 + n % 2 * 4, h=400)
    shoot(real, OrbitCamera(), 10, w=600, h=400)
    assert on_card(real) - before < 60


CODE = """
public partial struct Digging : IComponent
{
    public ObjectLink Wood;
    int n;

    void Update()
    {
        var p = new Vector3(MathF.Cos(++n * .03f) * 10, 0, MathF.Sin(n * .03f) * 10);
        Terrain.Raise(p, 3, n % 2 == 0 ? .3f : -.3f);
        Terrain.Paint(p, 2, 1 + n % 4);
        if (n % 10 == 0) { Trees.Remove(p, 4); Trees.Plant(Wood, p); }
    }
}
"""


@built
def test_digging_in_game(game, tmp_path):                        # noqa: F811
    """Игра каждый кадр копает, красит, рубит и сажает; рядом трава, эффект и Plasma."""
    from test_resident import red_box
    win, doc = game, game.doc
    red_box(tmp_path / "Models/Box.gltf")
    vfx_files.save(tmp_path / "E.pgvfx", vfx_files.starter())
    presets.create(doc, "terrain")
    win.inspector.add_component("Grass")
    wood, effect, probes = (presets.create(doc, p) for p in ("trees", "vfx", "light_probes"))
    doc.patch("x", "scene", wood, ["components", "Trees", "Model"], "Models/Box.gltf")
    doc.patch("x", "scene", effect, ["components", "VisualEffect", "Graph"], "E.pgvfx")
    doc.patch("x", "scene", probes, ["components", "LightProbes", "Mode"], "Plasma")
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Digging.cs").write_text(CODE)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    digger = presets.create(doc, "empty")
    win.inspector.add_component("Digging")
    doc.patch("x", "scene", digger, ["components", "Digging", "Wood"], wood)
    play(win)
    heard = []
    win.play.session.profile.connect(heard.append)
    win.play.session.send(type="profile", on=True)

    def used():
        heard.clear()
        wait(lambda: len(heard) > 1)
        return heard[-1]["buffers"] + heard[-1]["textures"]
    pause(4000)
    before = used()
    pause(8000)
    grown = (used() - before) / MB
    assert not errors(win), errors(win)
    assert grown < 3, grown

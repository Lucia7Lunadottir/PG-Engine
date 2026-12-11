"""Анимируется любое поле: свет, материал, числа из кода."""
import json

import pytest
from PyQt6.QtCore import QEvent, QPointF, Qt
from PyQt6.QtGui import QColor, QKeyEvent, QVector3D
from PyQt6.QtWidgets import QLineEdit

from pg_editor.core.anim import anim_clip as ac, anim_fields
from pg_editor.panels.inspector.field_keys import FieldKeys
from pg_editor.scene.camera import OrbitCamera, Projector
from test_engine import built, is_red, real, scene, shoot, wait    # noqa: F401
from test_play import errors, game, pause, play                  # noqa: F401
from test_tools import place


def clip_of(win):
    return win.animation.own


def key(win, *path, time=0.0, section="scene", value=None):
    win.animation.time = time
    item = win.doc.data["scene"][win.animation.item]
    win.clips.key_field(section, path, value if value is not None else item["components"][path[1]][path[2]])


@pytest.mark.parametrize("value", ["#ff8000", [1.0, 2.0, 3.0], 5, True, .25])
def test_key_and_back(value):
    from pg_editor.core.schema import Field
    kind = {str: "color", list: "vec3", int: "int", bool: "bool", float: "float"}[type(value)]
    assert anim_fields.from_key(Field("x", kind, value), anim_fields.to_key(value)) == value


def test_text_is_not_animated():
    assert anim_fields.to_key("Textures/a.png") is None and anim_fields.to_key("#zzzzzz") is None


def test_pressing_i_makes_clip_and_key(game):                    # noqa: F811
    win = game
    win.show()
    lamp = place(win, "lamp", 0, 2, 0)
    win.doc.select("scene", [lamp])
    path, editor = next(e for e in win.inspector.editors if e[0][-1] == "Intensity")
    keys = win.inspector.findChild(FieldKeys)
    assert keys.press(editor.mapToGlobal(editor.rect().center()))
    track = ac.find(clip_of(win), "Field", "Light.Intensity")
    assert track["keys"] == [[0.0, float(win.doc.data["scene"][lamp]["components"]["Light"]["Intensity"])]]
    assert win.doc.data["scene"][lamp]["components"]["Animator"]["Idle"] == win.animation.clip      # сразу и играет
    win.animation.seek(.5)
    win.doc.patch("x", "scene", lamp, ["components", "Light", "Intensity"], 5.0)
    path, editor = next(e for e in win.inspector.editors if e[0][-1] == "Intensity")
    win.inspector.ensureWidgetVisible(editor)
    pause(100)
    assert keys.press(editor.mapToGlobal(editor.rect().center()))
    assert [k for k, _v in ac.find(clip_of(win), "Field", "Light.Intensity")["keys"]] == [0.0, .5]
    assert not keys.press(win.mapToGlobal(win.rect().center()))         # не над полем


def test_letter_is_not_stolen_from_text(win):
    keys = win.inspector.findChild(FieldKeys)
    box = QLineEdit(win)
    box.show()
    box.setFocus()
    event = QKeyEvent(QEvent.Type.KeyPress, Qt.Key.Key_I, Qt.KeyboardModifier.NoModifier, "i")
    assert not keys.eventFilter(box, event)


def test_physics_field_is_refused(game):                         # noqa: F811
    cube = place(game, "cube", 0, 0, 0)
    game.doc.select("scene", [cube])
    key(game, "components", "Collider", "Friction")
    assert clip_of(game) is None or not clip_of(game)["tracks"]


def center(image):
    return image.pixelColor(image.width() // 2, image.height() // 2)


def animated_cube(win, tmp_path, material):
    """Куб перед камерой, который за секунду из красного становится синим."""
    for item in [i for i, e in win.doc.data["scene"].items() if e["name"] in ("Pony",)]:
        win.doc.edit("x", "scene", {item: None})
    cube = place(win, "cube", 0, 1, 0)
    win.doc.patch("x", "scene", cube, ["components", "Transform", "Scale"], [4, 4, 4])
    other = place(win, "cube", 30, 1, 0)
    target = "MeshRenderer.Color"
    if material:
        (tmp_path / "Materials").mkdir(exist_ok=True)
        (tmp_path / "Materials/m.pgmaterial").write_text(json.dumps({"Color": "#ff0000", "Roughness": 1}))
        for i in (cube, other):
            win.doc.patch("x", "scene", i, ["components", "MeshRenderer", "Material"], "Materials/m.pgmaterial")
        target = "Material.Color"
    win.doc.select("scene", [cube])
    clip = {**ac.empty(), "length": 2.0, "loop": False, "tracks": [{"kind": "Field", "target": target, "keys": [[0, [1, 0, 0]], [1, [0, 0, 1]]]}]}
    (tmp_path / "Animations").mkdir(exist_ok=True)
    (tmp_path / "Animations/c.pganim").write_text(json.dumps(clip))
    win.inspector.add_component("Animator")
    win.doc.patch("x", "scene", cube, ["components", "Animator", "Idle"], "Animations/c.pganim")
    return cube, other


@built
@pytest.mark.parametrize("material", [False, True])
def test_color_changes_in_game(game, tmp_path, material):        # noqa: F811
    win = game
    animated_cube(win, tmp_path, material)
    play(win)
    wait(lambda: center(win.game_view.image).blue() > 2 * center(win.game_view.image).red() + 20, 15000)
    assert not errors(win), errors(win)


@built
@pytest.mark.parametrize("field,end", [("Color", [0, 1, 0]), ("Opacity", 0), ("Emission", [0, 1, 0])])
def test_material_is_animated_in_scene_and_returns(real, tmp_path, field, end):      # noqa: F811
    """Два куба с общим материалом: меняется только свой, а после просмотра всё как было."""
    (tmp_path / "m.pgmaterial").write_text(json.dumps({"Color": "#ff0000", "Roughness": 1}))
    start = {"Color": [1, 0, 0], "Opacity": 1, "Emission": [0, 0, 0]}[field]
    tracks = [{"kind": "Field", "target": f"Material.{field}", "keys": [[0, start], [1, end]]}]
    if field == "Emission":
        tracks.append({"kind": "Field", "target": "Material.EmissionPower", "keys": [[0, 0], [1, 20]]})
    (tmp_path / "c.pganim").write_text(json.dumps({"length": 1, "loop": False, "tracks": tracks}))
    real.open_project(str(tmp_path))
    data = scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", [0, 1, 0], [0] * 3, [1] * 3), ("cube", [3, 1, 0], [0] * 3, [1] * 3))
    for i in "12":
        data["scene"][i]["components"]["MeshRenderer"]["Material"] = "m.pgmaterial"
    real.doc.reset(data)
    camera, centre = OrbitCamera(), QPointF(200, 150)
    other = Projector(camera, 400, 300).point(QVector3D(3, 1, 0))

    def look(time, clip="c.pganim"):
        real.send(type="preview", id="1", clip=clip, time=time)
        return shoot(real, camera, 6)
    assert is_red(look(0), centre)
    image = look(1)
    assert not is_red(image, centre) and is_red(image, other)
    assert is_red(look(0), centre)
    look(1)
    image = look(0, "")
    assert is_red(image, centre) and is_red(image, other)


@built
def test_light_is_animated_in_scene_and_returns(real, tmp_path):       # noqa: F811
    (tmp_path / "c.pganim").write_text(json.dumps({"length": 1, "loop": False, "tracks": [{"kind": "Field", "target": "Light.Color", "keys": [[0, [0, 0, 0]], [1, [1, 1, 1]]]}]}))
    real.open_project(str(tmp_path))
    data = scene(("lamp", [0, 3, 2], [0] * 3, [1] * 3), ("cube", [0, 1, 0], [0] * 3, [1] * 3))
    real.doc.reset(data)
    camera, centre = OrbitCamera(), QPointF(200, 150)
    light = lambda image: QColor(image.pixel(centre.toPoint())).red()       # noqa: E731
    usual = light(shoot(real, camera, 6))
    real.send(type="preview", id="0", clip="c.pganim", time=0)
    assert light(shoot(real, camera, 4)) < usual / 3
    real.send(type="preview", id="0", clip="", time=0)
    assert abs(light(shoot(real, camera, 4)) - usual) < 6


@built
def test_script_number_and_light_are_animated(game, tmp_path):   # noqa: F811
    win = game
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Show.cs").write_text("public partial struct Show4 : IComponent { public float Power; void Update() { if (Power > 7) Console.WriteLine($\"POWER {Power > 9}\"); } }")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    lamp = place(win, "lamp", 0, 2, 0)
    win.doc.select("scene", [lamp])
    win.inspector.add_component("Show4")
    key(win, "components", "Show4", "Power", value=0.0)
    key(win, "components", "Show4", "Power", time=.5, value=10.0)
    key(win, "components", "Light", "Intensity", value=0.0)
    key(win, "components", "Light", "Intensity", time=.5, value=3.0)
    win.workspace.saving.emit()
    play(win)
    wait(lambda: any("POWER True" in x for _l, x in win.lines), 15000)
    pause(500)
    assert not errors(win), errors(win)


# --- анимировать всё -----------------------------------------------------------------------------------
def test_every_component_and_choices_can_be_keyed(win):
    """Любой компонент, кроме физики; выбор из списка и файл — ступенькой; и сам объект: включён или нет."""
    cube = place(win, "cube", 0, 0, 0)
    win.doc.select("scene", [cube])
    for name in ("ParticleSystem", "AudioSource"):
        win.inspector.add_component(name)
    names = dict(anim_fields.of(win.doc, win.workspace.project, cube))
    assert anim_fields.ACTIVE in names and "MeshRenderer.Material" in names and "AudioSource.Clip" in names
    assert any(n.startswith("ParticleSystem.") for n in names)
    assert [n for n in names if n.startswith("Collider.")] == ["Collider.Enabled"]      # поля физики — нет, а включить/выключить — да
    field = names["MeshRenderer.Mesh"]
    assert anim_fields.to_key("Sphere", field) == "Sphere" and anim_fields.from_key(field, "Sphere") == "Sphere"
    clip = ac.set_key(ac.set_key(ac.empty(), "Field", "MeshRenderer.Mesh", 0, "Cube"), "Field", "MeshRenderer.Mesh", 1, "Sphere")
    assert ac.sample(clip, "Field", "MeshRenderer.Mesh", .99) == "Cube" and ac.sample(clip, "Field", "MeshRenderer.Mesh", 1) == "Sphere"


def test_childrens_fields_are_in_parents_clip(win):
    """Фонарь — ребёнок пони: его свет ключуется в клипе пони как «Lamp/Light.Intensity»."""
    parent = place(win, "cube", 0, 0, 0)
    lamp = place(win, "lamp", 0, 2, 0)
    win.doc.edit("x", "scene", {lamp: {**win.doc.copy("scene", lamp), "parent": parent, "name": "Lamp"}})
    names = dict(anim_fields.of(win.doc, win.workspace.project, parent))
    assert "Lamp/Light.Intensity" in names and "Lamp/Object.Active" in names
    item = win.doc.data["scene"][parent]
    assert anim_fields.value(win.doc, win.workspace.project, item, "Lamp/Light.Intensity") == win.doc.data["scene"][lamp]["components"]["Light"]["Intensity"]
    assert anim_fields.find(win.doc, win.workspace.project, item, "Lamp/Light.Intensity").kind == "float"


@built
def test_child_light_follows_parent_clip(real, tmp_path):        # noqa: F811
    """В клипе куба — свет его ребёнка: в просмотре клипа свет гаснет, после — возвращается."""
    (tmp_path / "c.pganim").write_text(json.dumps({"length": 1, "loop": False, "tracks": [
        {"kind": "Field", "target": "Lamp/Light.Intensity", "keys": [[0, 0.0], [1, 0.0]]}]}))
    real.open_project(str(tmp_path))
    data = scene(("cube", [0, 1, 0], [0] * 3, [1] * 3), ("light", [0, 3, 2], [-60, 0, 0], [1] * 3), ("cube", [0, 0, 0], [0] * 3, [20, .1, 20]))
    data["scene"]["1"].update(parent="0", name="Lamp")
    data["scene"]["1"]["components"]["Light"].update(Type="Point", Intensity=30.0, Range=10.0, Color="#ffffff")
    data["scene"]["2"]["components"]["MeshRenderer"]["Color"] = "#ffffff"
    real.doc.reset(data)
    camera = OrbitCamera()

    def light(clip):
        real.send(type="preview", id="0", clip=clip, time=.5)
        image = shoot(real, camera, 6)
        return QColor(image.pixel(200, 250)).lightness()
    lit = light("")
    dark = light("c.pganim")
    assert dark < lit - 15, (lit, dark)
    assert light("") > lit - 5                                     # после просмотра — как было


@built
def test_clip_switches_material_and_object_in_game(game, tmp_path):     # noqa: F811
    """Клип меняет файл материала (красный → зелёный) и выключает второй куб."""
    win = game
    for item in [i for i, e in win.doc.data["scene"].items() if e["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    (tmp_path / "Materials").mkdir(exist_ok=True)
    for name, color in (("Red", "#ff0000"), ("Green", "#00ff00")):
        (tmp_path / f"Materials/{name}.pgmaterial").write_text(json.dumps({"Color": color, "Roughness": 1}))
    cube = place(win, "cube", 0, 1, 0)
    win.doc.patch("x", "scene", cube, ["components", "Transform", "Scale"], [4, 4, 4])
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "Materials/Red.pgmaterial")
    tracks = [{"kind": "Field", "target": "MeshRenderer.Material", "keys": [[0, "Materials/Red.pgmaterial"], [.6, "Materials/Green.pgmaterial"]]}]
    (tmp_path / "Animations").mkdir(exist_ok=True)
    (tmp_path / "Animations/swap.pganim").write_text(json.dumps({**ac.empty(), "length": 2.0, "loop": False, "tracks": tracks}))
    (tmp_path / "Animations/off.pganim").write_text(json.dumps({**ac.empty(), "length": 2.0, "loop": False,
                                                                "tracks": [{"kind": "Field", "target": "Object.Active", "keys": [[0, 1.0], [.6, 0.0]]}]}))
    win.doc.select("scene", [cube])
    win.inspector.add_component("Animator")
    win.doc.patch("x", "scene", cube, ["components", "Animator", "Idle"], "Animations/swap.pganim")
    play(win)
    wait(lambda: center(win.game_view.image).green() > 2 * center(win.game_view.image).red() + 20, 15000)    # стал зелёным
    win.play.stop()
    win.doc.patch("x", "scene", cube, ["components", "Animator", "Idle"], "Animations/off.pganim")
    play(win)
    wait(lambda: is_red(win.game_view.image, QPointF(win.game_view.image.width() / 2, win.game_view.image.height() / 2)))
    wait(lambda: not is_red(win.game_view.image, QPointF(win.game_view.image.width() / 2, win.game_view.image.height() / 2)), 15000)     # выключился
    assert not errors(win), errors(win)


TICK = """
using System;
using PG;

public partial struct Tick : IComponent
{
    public string Word;
    int n;

    void Update(ObjectLink self)
    {
        n++;
        if (n % 10 == 0) Console.WriteLine($"{Word} {n} {(World.Current?.Time.Total ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture)}");
    }
}
"""


@built
def test_clip_switches_one_component_and_keeps_its_state(game, tmp_path):     # noqa: F811
    """Её 09.12: включение отдельного компонента клипом («Tick.Enabled»). Выключенный компонент молчит, включённый —
    продолжает счёт с того же места (как enabled в Unity). Выключенный в сцене (галочка карточки) клип включает."""
    win = game
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Tick.cs").write_text(TICK)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    cube = place(win, "cube", 0, .5, 0)
    win.doc.select("scene", [cube])
    win.inspector.add_component("Tick")
    names = dict(anim_fields.of(win.doc, win.workspace.project, cube))
    assert "Tick.Enabled" in names and "Transform.Enabled" not in names
    win.doc.patch("x", "scene", cube, ["components", "Tick", "Word"], "A")
    sleeper = place(win, "cube", 3, .5, 0)
    win.doc.select("scene", [sleeper])
    win.inspector.add_component("Tick")
    win.doc.patch("x", "scene", sleeper, ["components", "Tick", "Word"], "B")
    win.doc.patch("x", "scene", sleeper, ["off"], ["Tick"])                        # галочка карточки снята
    assert anim_fields.value(win.doc, win.workspace.project, win.doc.data["scene"][sleeper], "Tick.Enabled") is False
    (tmp_path / "Animations").mkdir(exist_ok=True)
    (tmp_path / "Animations/pause.pganim").write_text(json.dumps({**ac.empty(), "length": 3.0, "loop": False, "tracks": [
        {"kind": "Field", "target": "Tick.Enabled", "keys": [[0, 1.0, "step"], [.5, 0.0, "step"], [1.5, 1.0, "step"]]}]}))
    (tmp_path / "Animations/wake.pganim").write_text(json.dumps({**ac.empty(), "length": 3.0, "loop": False, "tracks": [
        {"kind": "Field", "target": "Tick.Enabled", "keys": [[0, 0.0, "step"], [1.0, 1.0, "step"]]}]}))
    keyed = ac.set_key(ac.empty(), "Field", "Tick.Enabled", 1.0, 1.0)                 # редактор так их и пишет
    assert ac.find(keyed, "Field", "Tick.Enabled")["keys"] == [[1.0, 1.0, "step"]]
    for target, clip in ((cube, "pause"), (sleeper, "wake")):
        win.doc.select("scene", [target])
        win.inspector.add_component("Animator")
        win.doc.patch("x", "scene", target, ["components", "Animator", "Idle"], f"Animations/{clip}.pganim")
    win.doc.select("scene", [])
    play(win)
    wait(lambda: any(t.startswith("B ") for _l, t in win.lines) and sum(t.startswith("A ") for _l, t in win.lines) > 12, 20000)
    ticks = [(int(t.split()[1]), float(t.split()[2])) for _l, t in win.lines if t.startswith("A ")]
    counts = [n for n, _t in ticks]
    assert counts == list(range(10, 10 * len(counts) + 1, 10)), counts                 # счёт не начинался заново
    gaps = [b - a for (_n, a), (_m, b) in zip(ticks, ticks[1:])]
    assert .8 < max(gaps) < 1.2, gaps                                                  # но была пауза ~1 с: компонент снимали
    woke = [float(t.split()[2]) for _l, t in win.lines if t.startswith("B ")]
    assert woke and woke[0] > .9, woke                                                 # выключенный в сцене — заговорил после 1 с
    assert not errors(win), errors(win)
    win.play.stop()

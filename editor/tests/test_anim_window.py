"""Окно «Анимация»."""
import json

import pytest
from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QVector3D
from PyQt6.QtTest import QTest

from helpers import drag
from pg_editor.core import anim_clip as ac
from test_animation import blender, pole, red_width              # noqa: F401
from test_assets import real, shoot                              # noqa: F401
from test_resident import red_box
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401
from test_tools import place


def test_keys_are_set_moved_and_sampled():
    clip = ac.set_key(ac.empty(), "Turn", "Head", 0, [0, 0, 0])
    clip = ac.set_key(clip, "Turn", "Head", 1, [0, 90, 0])
    assert ac.sample(clip, "Turn", "Head", .5) == [0, 45, 0] and ac.sample(clip, "Turn", "Head", 9) == [0, 90, 0]
    again = ac.set_key(clip, "Turn", "Head", 1.001, [0, 10, 0])          # почти там же — тот же ключ
    assert len(ac.find(again, "Turn", "Head")["keys"]) == 2 and ac.find(clip, "Turn", "Head")["keys"][1][1] == [0, 90, 0]
    moved = ac.move_key(clip, "Turn", "Head", 1, .5)
    assert [k[0] for k in ac.find(moved, "Turn", "Head")["keys"]] == [0, .5]
    empty = ac.remove_key(ac.remove_key(clip, "Turn", "Head", 0), "Turn", "Head", 1)
    assert empty["tracks"] == [] and ac.sample(empty, "Scale", "", 0) == [1, 1, 1]


@pytest.mark.parametrize("raw", [{}, {"length": "x", "tracks": 5}, {"length": -1, "loop": 1, "tracks": [None, {"kind": "Nope"}, {"kind": "Turn", "target": "a", "keys": [5, [0], ["a", 1], [0, [1, 2]]]}]}])
def test_bad_file_becomes_empty_clip(tmp_path, raw):
    (tmp_path / "a.pganim").write_text(json.dumps(raw))
    assert ac.load(tmp_path / "a.pganim") == ac.empty()


def test_broken_json_is_refused(tmp_path):
    (tmp_path / "a.pganim").write_text("[")
    with pytest.raises(ValueError):
        ac.load(tmp_path / "a.pganim")


@pytest.fixture
def door(game, tmp_path):                                        # noqa: F811
    """Красный куб, выделен; в окне открыта новая анимация."""
    win = game
    win.door = place(win, "cube", 0, .5, 0)
    win.doc.patch("x", "scene", win.door, ["components", "MeshRenderer", "Color"], "#ff0000")
    win.doc.select("scene", [win.door])
    win.docks["animation"].raise_()
    win.clips.new()
    return win


def test_new_clip_is_opened_and_given_to_object(door, tmp_path):
    key = door.animation.clip
    assert key == "Animations/Анимация.pganim" and (tmp_path / key).exists()
    assert door.doc.data["scene"][door.door]["components"]["Animator"]["Idle"] == key


def test_keys_edit_undo_and_save(door, tmp_path):
    panel = door.animation
    panel.add_key()
    panel.seek(1.0)
    panel._pick(("Position", ""))
    panel.targets.vector.edited.emit([4.0, .5, 0.0])
    assert [k[0] for k in ac.find(panel.own, "Position", "")["keys"]] == [0, 1]
    assert panel.lane.rows[0] == ("Position", [0, 1])
    door.workspace.save_to(str(tmp_path / "Scenes/Main.pgscene"))
    assert ac.load(tmp_path / panel.clip) == panel.own
    door.doc.undo.undo()
    assert len(ac.find(panel.own, "Position", "")["keys"]) == 1


def test_event_is_a_track(door):
    panel = door.animation
    panel.seek(.5)
    panel.edit.set_value(("Event", "Step"), panel.time, 0.0)
    assert ac.find(panel.own, "Event", "Step")["keys"] == [[.5, 0.0]] and panel.lane.rows == [("⚑ Step", [.5])]
    panel.lane.row_picked.emit(0)
    panel.lane.key_removed.emit(0, .5)
    assert panel.own["tracks"] == []


@built
def test_event_reaches_the_code(door, tmp_path):
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Ears.cs").write_text("""
public partial struct Ears : IComponent
{
    public int Heard;
    void OnAnimationEvent(AnimationEvent e, ObjectLink me) => Console.WriteLine($"HEARD {me.Name} {e.Name} {++Heard}");
}
""")
    door.play.build()
    wait(lambda: not door.play.building, 60000)
    assert not errors(door), errors(door)
    door.doc.select("scene", [door.door])
    door.inspector.add_component("Ears")
    door.animation.seek(.2)
    door.animation.edit.set_value(("Event", "Step"), .2, 0.0)
    name = door.doc.data["scene"][door.door]["name"]
    play(door)
    wait(lambda: any(f"HEARD {name} Step 2" in x for _l, x in door.lines), 20000)
    assert not errors(door), errors(door)


def test_timeline_mouse(door):
    panel, lane = door.animation, door.animation.lane
    panel.add_key()
    lane.resize(700, 200)
    drag(lane, QPointF(lane.x_of(0), lane.y_of(0)), QPointF(lane.x_of(.5), lane.y_of(0)))
    assert abs(ac.find(panel.own, "Position", "")["keys"][0][0] - .5) < .02
    QTest.mouseClick(lane, Qt.MouseButton.LeftButton, pos=QPointF(lane.x_of(.25), 10).toPoint())
    assert abs(panel.time - .25) < .01
    at = ac.find(panel.own, "Position", "")["keys"][0][0]
    QTest.mouseClick(lane, Qt.MouseButton.LeftButton, pos=QPointF(lane.x_of(at), lane.y_of(0)).toPoint())
    QTest.keyClick(lane, Qt.Key.Key_Delete)
    assert ac.find(panel.own, "Position", "") is None and door.door in door.doc.data["scene"]


@built
@pytest.mark.parametrize("model", (False, True))
def test_object_moves_in_game(door, tmp_path, model):
    """Движется и готовая форма, и модель из файла без костей."""
    win, panel = door, door.animation
    if model:
        red_box(tmp_path / "Box.gltf")
        win.doc.patch("x", "scene", win.door, ["components", "MeshRenderer", "Model"], "Box.gltf")
    for item in [i for i, e in win.doc.data["scene"].items() if e["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    panel.add_key()
    panel.seek(1.0)
    panel._pick(("Scale", ""))
    panel.targets.vector.edited.emit([6.0, 1.0, 1.0])
    play(win)
    wait(lambda: red_width(win.game_view.image) > 0)
    widths = []
    for _ in range(14):
        pause(120)
        widths.append(red_width(win.game_view.image))
    assert max(widths) > min(widths) * 2, widths
    assert not errors(win), errors(win)


def test_deleted_object_and_empty_selection_are_fine(door):
    panel = door.animation
    panel.toggle()
    door.doc.delete("x", "scene", [door.door])
    panel._tick()
    panel.add_key()
    panel.open("")
    panel.open("Animations/Нет такой.anim")
    door.doc.select("scene", [])


@blender
@built
def test_preview_bends_the_model_in_scene(real, tmp_path, pole):                 # noqa: F811
    """Клип виден прямо в сцене, а потом модель возвращается в обычную позу."""
    import shutil
    from pg_editor.scene.camera import OrbitCamera
    from test_assets import show
    (tmp_path / "Models").mkdir()
    shutil.copy(pole, tmp_path / "Models/Pole.glb")
    show(real, tmp_path, Model="Models/Pole.glb")
    camera = OrbitCamera()
    camera.look_from("front")
    item = next(i for i, e in real.doc.data["scene"].items() if e["components"].get("MeshRenderer", {}).get("Model"))
    rest = red_width(shoot(real, camera, 2))
    told = []
    real.clip.connect(told.append)
    real.send(type="clip", name="Models/Pole.glb#Bend", model="Models/Pole.glb")
    real.send(type="preview", id=item, clip="Models/Pole.glb#Bend", time=.6)
    bent = red_width(shoot(real, camera, 2))
    assert told and told[0]["found"] and len(told[0]["joints"]) == 1 and told[0]["length"] > .9
    assert bent > rest * 1.8, (rest, bent)
    real.doc.data["clips"]["a.pganim"] = ac.empty()              # свой клип: повернуть кость
    own = ac.set_key(ac.empty(), "Turn", told[0]["joints"][0], 0, [0, 0, 70])
    real.doc.edit("x", "clips", {"a.pganim": own})
    real.send(type="preview", id=item, clip="a.pganim", time=0)
    assert red_width(shoot(real, camera, 2)) > rest * 1.8
    real.send(type="preview", id=item, clip="", time=0)
    assert abs(red_width(shoot(real, camera, 2)) - rest) <= 8

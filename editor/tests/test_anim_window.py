"""Окно «Анимация»: клип, его ключи и кривые через документ редактора. Само окно — на C# (engine/src/PG.Editor/Animation):
его мышь и рисование проверяют тесты на C# (CurveViewTests, AnimationPartsTests), окно в редакторе — test_animation_window.py."""
import json

import pytest
from PyQt6.QtGui import QVector3D

from helpers import run, bare_scene
from pg_editor.core.anim import anim_clip
from test_animation import blender, pole, red_width              # noqa: F401
from test_assets import real, shoot                              # noqa: F401
from test_resident import red_box
from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401
from test_tools import place
from test_input import live                                      # noqa: F401
from test_water import _warm


def test_keys_are_set_moved_and_sampled():
    clip = anim_clip.set_key(anim_clip.empty(), "Turn", "Head", 0, [0, 0, 0])
    clip = anim_clip.set_key(clip, "Turn", "Head", 1, [0, 90, 0])
    assert anim_clip.sample(clip, "Turn", "Head", .5) == [0, 45, 0] and anim_clip.sample(clip, "Turn", "Head", 9) == [0, 90, 0]
    again = anim_clip.set_key(clip, "Turn", "Head", 1.001, [0, 10, 0])          # почти там же — тот же ключ
    assert len(anim_clip.find(again, "Turn", "Head")["keys"]) == 2 and anim_clip.find(clip, "Turn", "Head")["keys"][1][1] == [0, 90, 0]
    moved = anim_clip.move_key(clip, "Turn", "Head", 1, .5)
    assert [key[0] for key in anim_clip.find(moved, "Turn", "Head")["keys"]] == [0, .5]
    empty = anim_clip.remove_key(anim_clip.remove_key(clip, "Turn", "Head", 0), "Turn", "Head", 1)
    assert empty["tracks"] == [] and anim_clip.sample(empty, "Scale", "", 0) == [1, 1, 1]


@pytest.mark.parametrize("raw", [{}, {"length": "x", "tracks": 5}, {"length": -1, "loop": 1, "tracks": [None, {"kind": "Nope"}, {"kind": "Turn", "target": "a", "keys": [5, [0], ["a", 1], [0, [1, 2]]]}]}])
def test_bad_file_becomes_empty_clip(tmp_path, raw):
    (tmp_path / "a.pganim").write_text(json.dumps(raw))
    assert anim_clip.load(tmp_path / "a.pganim") == anim_clip.empty()


def test_broken_json_is_refused(tmp_path):
    (tmp_path / "a.pganim").write_text("[")
    with pytest.raises(ValueError):
        anim_clip.load(tmp_path / "a.pganim")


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
    panel.pick(("Position", ""))
    run(door, "anim_set", value=[4.0, .5, 0.0])                   # число в поле значения под деревом
    assert [key[0] for key in anim_clip.find(panel.own, "Position", "")["keys"]] == [0, 1]
    assert panel.state()["rows"][0] == {"title": "Position", "keys": [0, 1]}
    door.workspace.save_to(str(tmp_path / "Scenes/Main.pgscene"))
    assert anim_clip.load(tmp_path / panel.clip) == panel.own
    door.doc.undo.undo()
    assert len(anim_clip.find(panel.own, "Position", "")["keys"]) == 1


def keyed(panel, values=((0, 0.0), (.5, 4.0), (1.0, 0.0))):
    for time, x in values:
        panel.edit.set_value(("Position", ""), time, [x, .5, 0.0])
    panel.pick(("Position", ""))
    panel.refresh()
    return panel


@pytest.mark.parametrize("mode,quarter", [("", 2.0), ("linear", 2.0), ("step", 0.0), ({"in": [0, 0, 0], "out": [16, 0, 0]}, 3.0)])
def test_curve_shapes(door, mode, quarter):
    panel = door.animation
    keyed(panel)
    panel.edit.set_mode(("Position", ""), 0, mode)
    assert anim_clip.sample(panel.own, "Position", "", .25)[0] == pytest.approx(quarter)
    panel.edit.set_value(("Position", ""), 0, [1.0, .5, 0.0])                    # новое значение вид кривой не сбрасывает
    assert anim_clip.find(panel.own, "Position", "")["keys"][0][2:] == ([mode] if mode else [])


def test_auto_curve_does_not_overshoot(door):
    keyed(door.animation, ((0, 0.0), (.3, 5.0), (.6, 5.5), (1.0, 5.5)))
    for time in (0, .3, .6, 1.0):
        door.animation.edit.set_mode(("Position", ""), time, "auto")
    values = [anim_clip.sample(door.animation.own, "Position", "", step / 50)[0] for step in range(51)]
    assert max(values) < 5.6 and values == sorted(values)


def test_curve_keys_are_dragged_and_arms_turned_by_commands(door, tmp_path):
    """То, о чём просит поле кривых окна: перенос ключа — одна отмена на всё движение, свои наклоны, удалить, новый ключ."""
    panel = keyed(door.animation)
    count = door.doc.undo.count()
    run(door, "anim_curve_drag", moves=[[.5, .52, [4.1, .5, 0.0]]], merge="g1")
    run(door, "anim_curve_drag", moves=[[.52, .55, [4.3, .5, 0.0]]], merge="g1")       # то же движение мыши
    key = anim_clip.find(panel.own, "Position", "")["keys"][1]
    assert key[:2] == [.55, [4.3, .5, 0.0]] and door.doc.undo.count() == count + 1
    run(door, "anim_curve_mode", times=[.55], mode={"in": [4, 0, 0], "out": [4, 0, 0]}, merge="m1")
    assert anim_clip.find(panel.own, "Position", "")["keys"][1][2] == {"in": [4, 0, 0], "out": [4, 0, 0]}
    assert panel.state()["keys"][1][2]["out"] == [4, 0, 0]       # окно получает ключи вместе с видом кривой
    door.workspace.saving.emit()
    assert anim_clip.load(tmp_path / panel.clip) == panel.own           # и читается обратно
    run(door, "anim_curve_drop", times=[.55])
    assert len(anim_clip.find(panel.own, "Position", "")["keys"]) == 2
    run(door, "anim_curve_add", time=.5)
    keys = anim_clip.find(panel.own, "Position", "")["keys"]
    assert len(keys) == 3 and keys[1][0] == .5
    panel.pick(None)
    with pytest.raises(ValueError):                              # дорожка не выбрана: править нечего
        run(door, "anim_curve_drop", times=[.5])


def test_clip_is_chosen_from_the_list(door):
    panel = door.animation
    assert [panel.clip, "Анимация"] in run(door, "anim_clips")
    run(door, "anim_open", clip="")
    assert panel.clip == "" and panel.own is None
    assert panel.state()["value"] == {"note": "Выберите анимацию сверху или создайте новую кнопкой «+»"}


@built
@pytest.mark.parametrize("mode", ["", "auto", "linear", "step", {"in": [5, 0, 0], "out": [-9, 0, 0]}])
def test_engine_draws_the_same_curve(real, tmp_path, mode):      # noqa: F811
    """Кривая в редакторе и в движке — одна и та же."""
    from test_engine import scene
    clip = {"length": 1.0, "loop": False, "smooth": True, "tracks": [{"kind": "Position", "target": "", "keys": [[0, [-2, 1, 0]], [.4, [1, 1, 0], *([mode] if mode else [])], [1, [-1, 1, 0]]]}]}
    (tmp_path / "c.pganim").write_text(json.dumps(clip))
    real.open_project(str(tmp_path))
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", [0, 1, 0], [0] * 3, [.6] * 3)))
    from pg_editor.scene.camera import OrbitCamera, Projector
    camera = OrbitCamera()
    camera.look_from("front")
    for time in (.5, .7, .9):
        real.send(type="preview", id="1", clip="c.pganim", time=time)
        image = shoot(real, camera, 3)
        x, y, z = anim_clip.sample(clip, "Position", "", round(time * 30) / 30)
        xs = [px for py in range(0, image.height(), 3) for px in range(0, image.width(), 2) if (color := image.pixelColor(px, py)).red() > 70 and color.green() < color.red() / 2 and color.blue() < color.red() / 2]
        left, right = min(xs), max(xs)
        want = Projector(camera, image.width(), image.height()).point(QVector3D(x, y, z)).x()
        assert abs((left + right) / 2 - want) < 6, (time, x)


def test_event_is_a_track(door):
    panel = door.animation
    panel.seek(.5)
    panel.edit.set_value(("Event", "Step"), panel.time, 0.0)
    assert anim_clip.find(panel.own, "Event", "Step")["keys"] == [[.5, 0.0]] and panel.state()["rows"] == [{"title": "⚑ Step", "keys": [.5]}]
    run(door, "anim_pick", row=0)
    assert panel.target == ("Event", "Step") and panel.state()["keys"] == []        # у события кривой нет
    run(door, "anim_remove_key", row=0, time=.5)
    assert panel.own["tracks"] == []
    run(door, "anim_add_event", name=" Jump ")                   # кнопка с флажком: имя события
    assert anim_clip.find(panel.own, "Event", "Jump")["keys"] == [[.5, 0.0]]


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


def test_lane_commands_move_and_remove_keys(door):
    """То, о чём просит лента ключей окна: перенести ключ (бегунок идёт за ним), перемотать, удалить."""
    panel = door.animation
    panel.add_key()
    run(door, "anim_move_key", row=0, old=0, new=.5)
    assert anim_clip.find(panel.own, "Position", "")["keys"][0][0] == .5 and panel.time == .5
    assert run(door, "anim_seek", time=.25) == {"time": .25, "playing": False}
    run(door, "anim_remove_key", row=0, time=.5)
    assert anim_clip.find(panel.own, "Position", "") is None and door.door in door.doc.data["scene"]


@built
@pytest.mark.parametrize("model", (False, True))
def test_object_moves_in_game(door, tmp_path, model):
    """Движется и готовая форма, и модель из файла без костей."""
    win, panel = door, door.animation
    if model:
        red_box(tmp_path / "Box.gltf")
        win.doc.patch("x", "scene", win.door, ["components", "MeshRenderer", "Model"], "Box.gltf")
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    panel.add_key()
    panel.seek(1.0)
    panel.pick(("Scale", ""))
    panel.set_value([6.0, 1.0, 1.0])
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
    assert panel.playing
    door.doc.delete("x", "scene", [door.door])
    assert not panel.playing                                     # объекта нет — играть некому
    panel.seek(.5)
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
    item = next(entity_id for entity_id, entity in real.doc.data["scene"].items() if entity["components"].get("MeshRenderer", {}).get("Model"))
    rest = red_width(shoot(real, camera, 2))
    told = []
    real.clip.connect(told.append)
    real.send(type="clip", name="Models/Pole.glb#Bend", model="Models/Pole.glb")
    real.send(type="preview", id=item, clip="Models/Pole.glb#Bend", time=.6)
    bent = red_width(shoot(real, camera, 2))
    assert told and told[0]["found"] and len(told[0]["joints"]) == 1 and told[0]["length"] > .9
    assert bent > rest * 1.8, (rest, bent)
    real.doc.data["clips"]["a.pganim"] = anim_clip.empty()              # свой клип: повернуть кость
    own = anim_clip.set_key(anim_clip.empty(), "Turn", told[0]["joints"][0], 0, [0, 0, 70])
    real.doc.edit("x", "clips", {"a.pganim": own})
    real.send(type="preview", id=item, clip="a.pganim", time=0)
    assert red_width(shoot(real, camera, 2)) > rest * 1.8
    real.send(type="preview", id=item, clip="", time=0)
    assert abs(red_width(shoot(real, camera, 2)) - rest) <= 8


UNITY_ANIM = """%YAML 1.1
--- !u!74 &7400000
AnimationClip:
  m_EulerCurves:
  - curve:
      m_Curve:
      - serializedVersion: 3
        time: 0
        value: {x: 0, y: 0, z: 0}
        inSlope: {x: 0, y: 0, z: 0}
        outSlope: {x: 0, y: 0, z: 0}
      - serializedVersion: 3
        time: 1
        value: {x: 0, y: 90, z: 0}
        inSlope: {x: 0, y: 0, z: 0}
        outSlope: {x: 0, y: 0, z: 0}
      m_RotationOrder: 4
    path: Armature/Bone
  m_AnimationClipSettings:
    m_StopTime: 1
    m_LoopTime: 1
"""


@built
def test_unity_clip_is_converted_to_own_and_links_follow(door, tmp_path):
    """Её 10.12: .anim «читать умеем, а редактировать нет». «Править» — свой клип рядом, ссылки — на него, .anim цел."""
    panel = door.animation
    (tmp_path / "Animations/Walk.anim").write_text(UNITY_ANIM)
    (tmp_path / "Animations/Pony.pgcontroller").write_text(json.dumps({"layers": [{"states": [{"name": "Walk", "clip": "Animations/Walk.anim"}]}]}))
    door.doc.patch("x", "scene", door.door, ["components", "Animator", "Idle"], "Animations/Walk.anim")
    panel.open("Animations/Walk.anim")
    assert not panel.own and panel.state()["convertible"] and "Править" in panel.state()["value"]["note"]
    new = door.clips.convert("Animations/Walk.anim")
    assert new == "Animations/Walk.pganim" and panel.clip == new and panel.own and not panel.state()["convertible"]
    clip = anim_clip.load(tmp_path / new)
    assert clip["from"] == "unity" and [(track["kind"], track["target"]) for track in clip["tracks"]] == [("BoneRotation", "Armature/Bone")]
    assert anim_clip.sample(clip, "BoneRotation", "Armature/Bone", 1) == [0, -90, 0]            # Unity зеркальна по X
    assert door.doc.data["scene"][door.door]["components"]["Animator"]["Idle"] == new
    assert "Animations/Walk.pganim" in (tmp_path / "Animations/Pony.pgcontroller").read_text() and (tmp_path / "Animations/Walk.anim").exists()
    door.doc.undo.undo()                                         # ссылка в сцене — с отменой, как любая правка
    assert door.doc.data["scene"][door.door]["components"]["Animator"]["Idle"] == "Animations/Walk.anim"


def test_bone_tracks_have_their_own_rows():
    """Сдвиг кости и поза из .anim — свои строки с подписью, а не ещё одна «Head»."""
    from pg_editor.app.animation_rows import row_title
    assert row_title({"kind": "Turn", "target": "Head"}) == "Head"
    assert row_title({"kind": "Place", "target": "Head"}) == "Head · Сдвиг"
    assert row_title({"kind": "BonePosition", "target": "Armature/Hips"}) == "Hips · Место"
    stepped = [[0, [0, 0, 0], {"in": [0, 0, 0], "out": [5, 5, 5], "step": True}], [1, [1, 1, 1]]]
    assert anim_clip.curve(stepped, 0, .5) == [0, 0, 0]                 # ступенька из .anim: наклон не мешает


def test_undo_of_a_value_shows_the_pose_again(door):
    """Её 10.12: «Ctrl-Z не работает в анимации» — отмена не показывала позу заново."""
    panel = door.animation
    panel.pick(("Turn", "Head"))
    run(door, "anim_set", value=[0, 30, 0])
    assert anim_clip.find(panel.own, "Turn", "Head")
    previews = []
    panel.preview.connect(lambda *arguments: previews.append(arguments))
    door.doc.undo.undo()
    assert not anim_clip.find(panel.own, "Turn", "Head") and previews


def _red_rows(image):
    rows = [y for y in range(0, image.height(), 2) for x in range(0, image.width(), 6)
            if (color := image.pixelColor(x, y)).red() > 150 and color.green() < 90 and color.blue() < 90]
    return (min(rows), max(rows)) if rows else None


@built
def test_child_moves_in_parent_clip(live, tmp_path):            # noqa: F811
    """Её 10.12: «анимация не готова» — ребёнок двигается в клипе родителя (место, поворот, размер по пути, как в Unity)."""
    win, panel = live, live.animation
    bare_scene(win)                                               # пометки поверх кадра (их рисует движок) — не считать
    win.door = place(win, "cube", 0, .5, 0)
    win.doc.select("scene", [win.door])
    win.docks["animation"].raise_()
    win.clips.new()
    wing = place(win, "cube", 1.5, 0, 0, parent=win.door)
    win.doc.patch("x", "scene", wing, ["components", "MeshRenderer", "Color"], "#ff0000")
    win.doc.patch("x", "scene", wing, ["name"], "Wing")
    win.doc.select("scene", [win.door])
    panel.refresh()
    assert ("Position", "Wing") in [(item["kind"], item["target"]) for group in panel.state()["groups"] for item in group["items"]]
    panel.pick(("Position", "Wing"))
    panel.add_key()                                              # ключ — место самого ребёнка, а не родителя
    assert anim_clip.find(panel.own, "Position", "Wing")["keys"][0][1] == [1.5, 0, 0]
    panel.seek(1.0)
    panel.edit.set_value(("Position", "Wing"), 1.0, [1.5, 3.0, 0.0])
    win.resize(1000, 700)
    win.tabs.setCurrentWidget(win.scene_page)
    win.viewport.camera.target, win.viewport.camera.distance = QVector3D(1, 1.5, 0), 9
    _warm(win)
    rows = []
    for time in (0.0, 1.0):
        panel.seek(time)
        panel._show()
        for _ in range(4):
            win.viewport.refresh()
            pause(400)
        rows.append(_red_rows(win.viewport.image))
    assert rows[0] and rows[1] and rows[1][0] < rows[0][0] - 30, rows           # на кадре 1 крыло выше
    assert win.doc.data["scene"][wing]["components"]["Transform"]["Position"] == [1.5, 0, 0]       # сцену клип не меняет


def test_many_keys_move_together_as_one_undo(door, tmp_path):
    """Её 10.12 («анимация не готова»): кривые как Graph Editor в Blender — перенос всех выделенных одной правкой.
    Рамку, выделение и мышь проверяет CurveViewTests на C#; здесь — что правка группы доходит до клипа одной отменой."""
    panel = keyed(door.animation, ((0, 0.0), (.4, 4.0), (.6, 4.0), (1.0, 0.0)))
    count = door.doc.undo.count()
    for x in (3.0, 2.0):                                         # два шага одного движения мыши
        run(door, "anim_curve_drag", moves=[[.4, .4, [x, .5, 0.0]], [.6, .6, [x, .5, 0.0]]], merge="group")
    keys = anim_clip.find(panel.own, "Position", "")["keys"]
    assert [key[1][0] for key in keys] == [0, 2, 2, 0] and door.doc.undo.count() == count + 1
    door.doc.undo.undo()
    assert [key[1][0] for key in anim_clip.find(panel.own, "Position", "")["keys"]] == [0, 4, 4, 0]
    run(door, "anim_curve_drop", times=[.4, .6])
    assert [key[0] for key in anim_clip.find(panel.own, "Position", "")["keys"]] == [0, 1.0]

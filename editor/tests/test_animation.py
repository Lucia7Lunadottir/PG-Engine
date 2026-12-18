"""Анимации: от файла до движения на экране."""
from helpers import editors
import shutil
import subprocess

import pytest
from PyQt6.QtCore import QMimeData, QPointF, Qt, QUrl
from PyQt6.QtGui import QDropEvent

from pg_editor.core.anim import clips
from pg_editor.core.assets import glb
from pg_editor.core import presets
from test_assets import blender
from test_engine import built, real, shoot, wait                  # noqa: F401
from test_play import errors, game, pause, play                  # noqa: F401
from test_tools import place

# столб из одной кости: клип Bend наклоняет его вбок
SCRIPT = """
import bpy, math
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.object.armature_add(); rig = bpy.context.object
bone = rig.data.bones[0].name
bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, 1)); cube = bpy.context.object
cube.scale = (.3, .3, 2); bpy.ops.object.transform_apply(location=True, scale=True)
m = bpy.data.materials.new("Red"); m.use_nodes = True
next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (1, 0, 0, 1)
cube.data.materials.append(m)
cube.vertex_groups.new(name=bone).add(range(len(cube.data.vertices)), 1, "REPLACE")
cube.modifiers.new("a", "ARMATURE").object = rig
cube.parent = rig
bpy.context.scene.render.fps = 30
cube.shape_key_add(name="Basis"); fat = cube.shape_key_add(name="Fat")
for k in fat.data: k.co.x *= 8
pose = rig.pose.bones[bone]; pose.rotation_mode = "XYZ"
rig.animation_data_create(); rig.animation_data.action = bpy.data.actions.new("Bend")
for frame, angle in ((1, 0), (16, 80), (31, 80)):
    pose.rotation_euler = (0, 0, 0); pose.rotation_euler[2] = math.radians(angle)
    pose.keyframe_insert("rotation_euler", frame=frame)
bpy.ops.export_scene.gltf(filepath=%r, export_format="GLB")
"""


@pytest.fixture(scope="module")
def pole(tmp_path_factory):
    path = tmp_path_factory.mktemp("glb") / "Pole.glb"
    subprocess.run(["blender", "--background", "--factory-startup", "--python-expr", SCRIPT % str(path)], check=True, capture_output=True, timeout=60)
    return path


def red_width(image):
    xs = [x for y in range(0, image.height(), 4) for x in range(0, image.width(), 4)
          if (color := image.pixelColor(x, y)).red() > 70 and color.green() < color.red() / 2 and color.blue() < color.red() / 2]
    return max(xs) - min(xs) if xs else 0


@blender
def test_clips_are_listed(tmp_path, pole):
    assert glb.animations(pole) == ["Bend"]
    for name in ("Models", "Animations", ".pg"):
        (tmp_path / name).mkdir()
    shutil.copy(pole, tmp_path / "Models/Pole.glb")
    (tmp_path / "Models/bad.glb").write_bytes(b"junk")
    (tmp_path / "Animations/Walk.anim").write_text("")
    (tmp_path / ".pg/Hidden.anim").write_text("")
    assert clips.in_project(tmp_path) == ["Animations/Walk.anim", "Models/Pole.glb#Bend"]


@blender
@built
@pytest.mark.parametrize("animated", [True, False])
def test_bone_bends_the_model_in_game(game, tmp_path, pole, animated):           # noqa: F811
    win = game
    shutil.copy(pole, tmp_path / "Models/Pole.glb")
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    win.assets.place_model(tmp_path / "Models/Pole.glb", win.viewport.camera.target)
    item = win.doc.selection["scene"][0]
    win.inspector.add_component("Animator")
    if animated:
        editor = next(field_editor for path, field_editor in editors(win) if path[-1] == "Idle")
        editor.search()
        assert [event.key for event in editor.picker.everything["asset"]] == ["Models/Pole.glb#Bend"]
        editor.picker.close()
        editor.edited.emit("Models/Pole.glb#Bend")
        assert win.doc.data["scene"][item]["components"]["Animator"]["Idle"] == "Models/Pole.glb#Bend"
    play(win)
    wait(lambda: red_width(win.game_view.image) > 0)
    widths = []
    for _ in range(12):
        pause(150)
        widths.append(red_width(win.game_view.image))
    if animated:
        assert max(widths) > min(widths) * 2, widths
    else:
        assert max(widths) - min(widths) <= 8, widths
    assert not errors(win), errors(win)


@blender
@built
@pytest.mark.parametrize("clip,word", [("Animations/Bad.anim", "Bad.anim"), ("Animations/None.anim", "None.anim"), ("Models/Pole.glb#Nope", "Nope")])
def test_bad_animation_is_explained(game, tmp_path, pole, clip, word):           # noqa: F811
    win = game
    shutil.copy(pole, tmp_path / "Models/Pole.glb")
    (tmp_path / "Animations").mkdir()
    (tmp_path / "Animations/Bad.anim").write_text("  m_RotationCurves:\n  - curve:\n      value: {x: ")
    win.assets.place_model(tmp_path / "Models/Pole.glb", win.viewport.camera.target)
    item = win.doc.selection["scene"][0]
    win.inspector.add_component("Animator")
    win.doc.patch("x", "scene", item, ["components", "Animator", "Idle"], clip)
    play(win)
    wait(lambda: any(word in error for error in errors(win)))
    assert win.play.playing                                      # игра идёт дальше


def test_drop_anim_on_field(game, tmp_path):                     # noqa: F811
    win = game
    (tmp_path / "Animations").mkdir()
    (tmp_path / "Animations/Walk.anim").write_text("")
    cube = place(win, "cube", 0, 0, 0)
    win.doc.select("scene", [cube])
    win.inspector.add_component("Animator")
    editor = next(field_editor for path, field_editor in editors(win) if path[-1] == "Walk")
    mime = QMimeData()
    mime.setUrls([QUrl.fromLocalFile(str(tmp_path / "Animations/Walk.anim"))])
    drop = QDropEvent(QPointF(5, 5), Qt.DropAction.CopyAction, mime, Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier)
    editor.eventFilter(editor.button, drop)
    assert win.doc.data["scene"][cube]["components"]["Animator"]["Walk"] == "Animations/Walk.anim"


@blender
@built
def test_blend_shape_slider_changes_the_model(game, tmp_path, pole):             # noqa: F811
    win = game
    shutil.copy(pole, tmp_path / "Models/Pole.glb")
    assert glb.shapes(tmp_path / "Models/Pole.glb") == ["Fat"]
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    win.assets.place_model(tmp_path / "Models/Pole.glb", win.viewport.camera.target)
    win.inspector.add_component("BlendShapes")
    editor = next(field_editor for path, field_editor in editors(win) if path[-1] == "Weights")
    assert list(editor.sliders) == ["Fat"]
    play(win)
    wait(lambda: red_width(win.game_view.image) > 0)
    pause(300)
    thin = red_width(win.game_view.image)
    editor.sliders["Fat"].setValue(100)                          # прямо во время игры
    pause(500)
    assert red_width(win.game_view.image) > thin * 3
    editor.sliders["Fat"].setValue(0)
    pause(500)
    assert abs(red_width(win.game_view.image) - thin) <= 12
    assert not errors(win), errors(win)


@blender
@built
@pytest.mark.parametrize("looks", [True, False])
def test_code_turns_the_bone(game, tmp_path, pole, looks):                       # noqa: F811
    """animator.LookAt кладёт столб набок; без него он стоит."""
    win = game
    shutil.copy(pole, tmp_path / "Models/Pole.glb")
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    call = 'animator.LookAt("Bone", t.Position + new Vector3(0, 50, 0), 1, 80);' if looks else ""
    (tmp_path / "Scripts/Gaze.cs").write_text("public partial struct Gaze : IComponent { void Update(ref Animator animator, ref Transform t) { %s } }" % call)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    win.assets.place_model(tmp_path / "Models/Pole.glb", win.viewport.camera.target)
    for name in ("Animator", "Gaze"):
        win.inspector.add_component(name)
    play(win)
    wait(lambda: red_width(win.game_view.image) > 0)
    pause(600)
    image = win.game_view.image
    ys = [y for y in range(0, image.height(), 4) for x in range(0, image.width(), 4) if (color := image.pixelColor(x, y)).red() > 70 and color.green() < color.red() / 2]
    assert not errors(win), errors(win)
    assert ys
    sizes[looks] = max(ys) - min(ys)
    if len(sizes) == 2:
        assert sizes[False] > sizes[True] * 1.3, sizes


sizes = {}


@blender
@built
@pytest.mark.parametrize("child", [False, True])
def test_spring_bone_bends_in_the_wind_without_animations(game, tmp_path, pole, child):      # noqa: F811
    """Ветер наклоняет столб. Компонент висит на самой модели или, рядом с Animator, на её ребёнке."""
    win = game
    shutil.copy(pole, tmp_path / "Models/Pole.glb")
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    win.assets.place_model(tmp_path / "Models/Pole.glb", win.viewport.camera.target)
    item = owner = win.doc.selection["scene"][0]
    if child:
        win.inspector.add_component("Animator")
        empty = presets.make(win.doc, "empty")
        empty["parent"] = owner
        win.doc.edit("x", "scene", {"spring": empty})
        win.doc.select("scene", ["spring"])
        item = "spring"
    win.inspector.add_component("SpringBone")
    editor = next(field_editor for path, field_editor in editors(win) if path[-1] == "Bones")
    assert editor.bones() == [("Bone", None)]
    editor.pick()
    editor.picker.items["Bone"].setCheckState(0, Qt.CheckState.Checked)
    editor.picker._done()
    assert win.doc.data["scene"][item]["components"]["SpringBone"]["Bones"] == "Bone"
    play(win)
    wait(lambda: red_width(win.game_view.image) > 0)
    pause(500)
    still = red_width(win.game_view.image)
    win.doc.patch("x", "scene", item, ["components", "SpringBone", "Wind"], [3.0, 0.0, 0.0])
    pause(1500)
    assert red_width(win.game_view.image) > still * 1.7, (still, red_width(win.game_view.image))
    assert not errors(win), errors(win)


@blender
@built
@pytest.mark.parametrize("component, fields", [("AimIK", {"Bones": "Bone", "Limit": 80.0}), ("ChainIK", {"Root": "Bone", "Tip": "Bone"}), ("TwoBoneIK", {"Bone": "Bone"})])
def test_ik_components(game, tmp_path, pole, component, fields):     # noqa: F811
    """AimIK наклоняет столб к цели; у одной кости цепочке и конечности сгибать нечего — и ничего не ломается."""
    win = game
    shutil.copy(pole, tmp_path / "Models/Pole.glb")
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    win.assets.place_model(tmp_path / "Models/Pole.glb", win.viewport.camera.target)
    item = win.doc.selection["scene"][0]
    target = presets.make(win.doc, "empty")
    target["components"]["Transform"]["Position"] = [50.0, 1.0, 0.0]
    win.doc.edit("x", "scene", {"target": target})
    win.doc.select("scene", [item])
    win.inspector.add_component(component)
    for name, value in {**fields, "Weight": 0.0}.items():
        win.doc.patch("x", "scene", item, ["components", component, name], value)
    win.doc.patch("x", "scene", item, ["components", component, "Target"], "target")
    play(win)
    wait(lambda: red_width(win.game_view.image) > 0)
    pause(500)
    before = win.game_view.image.copy()
    win.doc.patch("x", "scene", item, ["components", component, "Weight"], 1.0)
    pause(900)
    changed = sum(before.pixelColor(x, y) != win.game_view.image.pixelColor(x, y) for x in range(0, before.width(), 8) for y in range(0, before.height(), 8))
    assert (changed > 8) == (component == "AimIK"), changed
    assert not errors(win), errors(win)


@blender
@built
def test_spring_parts_are_shown_when_selected(real, tmp_path, pole):     # noqa: F811
    """Выделили столб с цепочкой и шаром: видны голубые и оранжевые линии. Выделение сняли — нет."""
    from pg_editor.scene.camera import OrbitCamera
    shutil.copy(pole, tmp_path / "Pole.glb")
    real.open_project(tmp_path)
    item = presets.make(real.doc, "model")
    item["components"]["MeshRenderer"]["Model"] = "Pole.glb"
    item["components"]["SpringBone"] = {"Bones": "Bone"}
    item["components"]["SpringCollider"] = {"Bone": "Bone", "Radius": 1.0}
    real.doc.reset({"scene": {"p": item}})

    def colors(chosen):
        real.doc.select("scene", chosen)
        image = shoot(real, OrbitCamera(), 4)
        all_ = [image.pixelColor(x, y) for x in range(0, 400) for y in range(0, 300)]
        return sum(color.red() > 200 and 60 < color.green() < 190 and color.blue() < 120 for color in all_)
    assert colors([]) < 5
    assert colors(["p"]) > 40
    assert colors([]) < 5


def green_width(image):
    xs = [x for y in range(0, image.height(), 3) for x in range(0, image.width(), 3)
          if (color := image.pixelColor(x, y)).green() > 90 and color.red() < color.green() / 2 and color.blue() < color.green() / 2]
    return max(xs) - min(xs) if xs else 0


@blender
@built
def test_particles_born_on_a_moving_model(game, tmp_path, pole):           # noqa: F811
    """Её 12.12: «частицам нельзя Mesh как Shape, особенно динамический» — Shape = Mesh, Self: частицы рождаются на
    гнущемся столбе в его позе сейчас, поэтому облако гнётся вместе с ним."""
    from pg_editor.core import presets
    win = game
    shutil.copy(pole, tmp_path / "Models/Pole.glb")
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    win.assets.place_model(tmp_path / "Models/Pole.glb", win.viewport.camera.target)
    item = win.doc.selection["scene"][0]
    win.inspector.add_component("Animator")
    win.doc.patch("x", "scene", item, ["components", "Animator", "Idle"], "Models/Pole.glb#Bend")
    sparks = presets.make(win.doc, "particles")["components"]["ParticleSystem"]
    sparks.update({"Shape": "Mesh", "MeshFrom": "Self", "Rate": 2000, "Lifetime": .08, "LifetimeSpread": 0, "Speed": 0, "SpeedSpread": 0,
                   "StartSize": .12, "SizeSpread": 0, "MaxParticles": 2000, "SizeOverLife": [[0, 1]], "Colors": [[0, "#00ff00", 1]], "Simulation": "GPU"})
    win.doc.patch("x", "scene", item, ["components", "ParticleSystem"], sparks)
    play(win)
    wait(lambda: green_width(win.game_view.image) > 0)
    widths = []
    for _ in range(12):
        pause(150)
        widths.append(green_width(win.game_view.image))
    assert max(widths) > min(widths) * 2, widths                    # облако частиц гнётся вместе со столбом
    assert not errors(win), errors(win)


@blender
@built
@pytest.mark.parametrize("mask, bends", [("Bone", True), ("", True), ("Nope", False)])
def test_timeline_override_track(game, tmp_path, pole, mask, bends):           # noqa: F811
    """Её 12.12: «Timeline, нельзя сделать Override анимации». Override-дорожка кладёт клип поверх своей анимации объекта —
    только кости маски (и их детей): у столба одна кость Bone; чужая кость в маске — столб не гнётся."""
    import json
    win = game
    shutil.copy(pole, tmp_path / "Models/Pole.glb")
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    win.assets.place_model(tmp_path / "Models/Pole.glb", win.viewport.camera.target)
    item = win.doc.selection["scene"][0]
    win.inspector.add_component("Animator")                         # своя анимация — никакая: столб прямой
    (tmp_path / "Bend.pgtimeline").write_text(json.dumps({"format": 1, "length": 30, "tracks": [
        {"id": "over", "type": "Animation", "target": item, "override": True, "mask": mask, "weight": 1,
         "clips": [{"start": 0, "length": 30, "clip": "Models/Pole.glb#Bend", "loop": True}]}]}))
    win.inspector.add_component("Director")
    win.doc.patch("x", "scene", item, ["components", "Director", "Timeline"], "Bend.pgtimeline")
    play(win)
    wait(lambda: red_width(win.game_view.image) > 0)
    widths = []
    for _ in range(12):
        pause(150)
        widths.append(red_width(win.game_view.image))
    if bends:
        assert max(widths) > min(widths) * 2, widths
    else:
        assert max(widths) - min(widths) <= 8, widths
    assert not errors(win), errors(win)


@blender
@built
def test_timeline_clip_blends_from_the_animators_own_animation(game, tmp_path, pole):           # noqa: F811
    """Её 14.12: «Blend Out и Blend In работают не в анимацию Animator, а в default позу модели». Пока клип дорожки Timeline
    появляется (Blend In), под ним — своя анимация объекта: столб продолжает гнуться, а не замирает в позе покоя."""
    import json
    win = game
    shutil.copy(pole, tmp_path / "Models/Pole.glb")
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    win.assets.place_model(tmp_path / "Models/Pole.glb", win.viewport.camera.target)
    item = win.doc.selection["scene"][0]
    win.inspector.add_component("Animator")
    win.doc.patch("x", "scene", item, ["components", "Animator", "Idle"], "Models/Pole.glb#Bend")      # своя анимация: гнётся
    # клип Timeline — тот же файл, но стоит на первом кадре (speed 0); появляется очень долго: в первые секунды его вес — почти ноль
    (tmp_path / "Still.pgtimeline").write_text(json.dumps({"format": 1, "length": 120, "tracks": [
        {"id": "main", "type": "Animation", "target": item,
         "clips": [{"start": 0, "length": 120, "clip": "Models/Pole.glb#Bend", "speed": 0, "loop": False, "blendIn": 120}]}]}))
    win.inspector.add_component("Director")
    win.doc.patch("x", "scene", item, ["components", "Director", "Timeline"], "Still.pgtimeline")
    play(win)
    wait(lambda: red_width(win.game_view.image) > 0)
    widths = []
    for _ in range(14):
        pause(150)
        widths.append(red_width(win.game_view.image))
    assert max(widths) > min(widths) * 1.5, widths                  # гнётся своей анимацией; было — стоял в позе покоя
    assert not errors(win), errors(win)

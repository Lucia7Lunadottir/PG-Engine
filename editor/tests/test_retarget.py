"""Анимация одного скелета на другом: клип «человека» играет «пони» с другими костями. Ядро переноса — engine/tests/PG.Core.Tests/RetargetTests.cs."""
import shutil
import subprocess

import pytest

from pg_editor.core import field_choices
from test_assets import blender
from test_engine import built, wait                              # noqa: F401
from test_play import errors, game, pause, play                  # noqa: F401

ARMATURE = """
import bpy, math
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.object.armature_add(enter_editmode=True); rig = bpy.context.object
bones = rig.data.edit_bones
bones.remove(bones[0])
made = {}
for name, parent, head, tail in %r:
    b = bones.new(name); b.head, b.tail = head, tail
    if parent: b.parent = made[parent]
    made[name] = b
bpy.ops.object.mode_set(mode="OBJECT")
"""

# «человек»: нога вниз из бёдер; клип Kick поднимает её вперёд на 90°
HUMAN = ARMATURE % [("Hips", None, (0, 0, 1), (0, 0, 1.2)), ("LeftUpLeg", "Hips", (.1, 0, 1), (.1, 0, .5)),
                    ("LeftLeg", "LeftUpLeg", (.1, 0, .5), (.1, 0, 0))] + """
bpy.ops.mesh.primitive_cube_add(size=.1, location=(0, 0, 1.1)); body = bpy.context.object
body.vertex_groups.new(name="Hips").add(range(len(body.data.vertices)), 1, "REPLACE")
body.modifiers.new("a", "ARMATURE").object = rig; body.parent = rig
bpy.context.scene.render.fps = 30
pose = rig.pose.bones["LeftUpLeg"]; pose.rotation_mode = "XYZ"
rig.animation_data_create(); rig.animation_data.action = bpy.data.actions.new("Kick")
for frame, angle in ((1, 0), (10, 90), (20, 0)):
    pose.rotation_euler = (math.radians(angle), 0, 0)
    pose.keyframe_insert("rotation_euler", frame=frame)
bpy.ops.export_scene.gltf(filepath=%r, export_format="GLB")
"""

# «пони»: другие имена, задняя нога из трёх костей; красный брусок — на ноге
PONY = ARMATURE % [("Spine", None, (0, 0, .8), (0, .4, .8)), ("LB Hip", "Spine", (.15, 0, .8), (.15, 0, .55)),
                   ("LB Upper Hoof", "LB Hip", (.15, 0, .55), (.15, 0, .3)), ("LB Lower Hoof", "LB Upper Hoof", (.15, 0, .3), (.15, 0, 0))] + """
bpy.ops.mesh.primitive_cube_add(size=1, location=(.15, 0, .4)); leg = bpy.context.object
leg.scale = (.12, .12, .8); bpy.ops.object.transform_apply(scale=True)
m = bpy.data.materials.new("Red"); m.use_nodes = True
next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (1, 0, 0, 1)
leg.data.materials.append(m)
leg.vertex_groups.new(name="LB Hip").add(range(len(leg.data.vertices)), 1, "REPLACE")
leg.modifiers.new("a", "ARMATURE").object = rig; leg.parent = rig
bpy.ops.export_scene.gltf(filepath=%r, export_format="GLB")
"""


def red_height(image):
    """Высота красной ноги на кадре: нога качается к камере и от неё, поэтому меняется именно высота."""
    ys = [y for y in range(0, image.height(), 3) for x in range(0, image.width(), 3)
          if (color := image.pixelColor(x, y)).red() > 70 and color.green() < color.red() / 2 and color.blue() < color.red() / 2]
    return max(ys) - min(ys) if ys else 0


@pytest.fixture(scope="module")
def models(tmp_path_factory):
    folder = tmp_path_factory.mktemp("rigs")
    for name, script in (("Human", HUMAN), ("Pony", PONY)):
        subprocess.run(["blender", "--background", "--factory-startup", "--python-expr", script % str(folder / f"{name}.glb")],
                       check=True, capture_output=True, timeout=60)
    return folder


@blender
@built
def test_pony_plays_human_clip(game, tmp_path, models):        # noqa: F811
    win = game
    (tmp_path / "Models").mkdir(exist_ok=True)
    for name in ("Human", "Pony"):
        shutil.copy(models / f"{name}.glb", tmp_path / f"Models/{name}.glb")
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    win.assets.place_model(tmp_path / "Models/Pony.glb", win.viewport.camera.target)
    item = win.doc.selection["scene"][0]
    win.inspector.add_component("Animator")
    win.doc.patch("x", "scene", item, ["components", "Animator", "Idle"], "Models/Human.glb#Kick")
    win.doc.patch("x", "scene", item, ["components", "Transform", "Scale"], [6, 6, 6])       # издалека камеры игры видно
    play(win)
    wait(lambda: red_height(win.game_view.image) > 0)
    heights = []
    for _ in range(16):
        pause(100)
        heights.append(red_height(win.game_view.image))
    assert max(heights) > min(heights) * 1.3, heights              # нога пони поднимается и опускается, хотя костей «LeftUpLeg» у неё нет
    assert not errors(win), errors(win)


@blender
def test_model_settings_pick_bones_of_that_model(models):
    names = [name for name, _parent in field_choices.bones_of_model(models, "Pony.glb")]
    assert names == ["Spine", "LB Hip", "LB Upper Hoof", "LB Lower Hoof"]


def green_y(image):
    ys = [y for y in range(0, image.height(), 3) for x in range(0, image.width(), 3)
          if (color := image.pixelColor(x, y)).green() > 110 and color.red() < color.green() / 2 and color.blue() < color.green() / 2]
    return sum(ys) / len(ys) if ys else None


@blender
@built
def test_item_holds_on_to_a_chain_of_another_skeleton(game, tmp_path, models):        # noqa: F811
    """Зелёный кубик держится за «LeftLeg» — у пони это копыто задней ноги, хоть кость и зовётся «LB Lower Hoof»."""
    from pg_editor.core import presets
    win = game
    (tmp_path / "Models").mkdir(exist_ok=True)
    for name in ("Human", "Pony"):
        shutil.copy(models / f"{name}.glb", tmp_path / f"Models/{name}.glb")
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    win.assets.place_model(tmp_path / "Models/Pony.glb", win.viewport.camera.target)
    pony = win.doc.selection["scene"][0]
    win.inspector.add_component("Animator")
    win.doc.patch("x", "scene", pony, ["components", "Animator", "Idle"], "Models/Human.glb#Kick")
    win.doc.patch("x", "scene", pony, ["components", "Transform", "Scale"], [6, 6, 6])
    cube = presets.make(win.doc, "cube")
    cube["parent"] = pony
    cube["components"]["Transform"]["Scale"] = [.06, .06, .06]
    cube["components"]["MeshRenderer"]["Color"] = "#00ff00"
    cube["components"]["BoneAttach"] = {"Owner": "", "Bone": "LeftLeg", "Offset": [.15, 0, 0], "Rotation": [0, 0, 0]}     # рядом с копытом, не внутри ноги
    win.doc.edit("x", "scene", {"held": cube})
    play(win)
    wait(lambda: green_y(win.game_view.image) is not None)
    places = []
    for _ in range(16):
        pause(100)
        places.append(green_y(win.game_view.image))
    found = [y for y in places if y is not None]
    assert found and max(found) - min(found) > 20, places          # ездит вместе с копытом
    assert not errors(win), errors(win)


def rest_turn(glb_path, bone):
    """Исходный поворот кости из .glb (x, y, z, w)."""
    import json
    import struct
    data = glb_path.read_bytes()
    size = struct.unpack_from("<I", data, 12)[0]
    nodes = json.loads(data[20:20 + size])["nodes"]
    return next(node.get("rotation", [0, 0, 0, 1]) for node in nodes if node.get("name") == bone)


def kick_anim(rest):
    """.anim, как его пишет Unity: настоящие повороты кости (зеркально по X), нога уходит вперёд на 90° и обратно."""
    import math
    x, y, z, w = rest
    sine = math.sin(math.pi / 4)
    turned = (w * sine + x * sine, y * sine + z * sine, z * sine - y * sine, w * sine - x * sine)     # rest · поворот на 90° вокруг X
    keys = "".join(f"""
      - serializedVersion: 3
        time: {time}
        value: {{x: {rotation[0]}, y: {-rotation[1]}, z: {-rotation[2]}, w: {rotation[3]}}}
        inSlope: {{x: 0, y: 0, z: 0, w: 0}}
        outSlope: {{x: 0, y: 0, z: 0, w: 0}}""" for time, rotation in ((0, rest), (.3, turned), (.6, rest)))
    return f"""%YAML 1.1
--- !u!74 &7400000
AnimationClip:
  m_Name: Kick
  m_RotationCurves:
  - curve:
      m_Curve:{keys}
    path: Armature/Hips/LeftUpLeg
  m_AnimationClipSettings:
    m_StopTime: 0.6
    m_LoopTime: 1
"""


@blender
@built
def test_pony_plays_a_unity_anim_made_for_another_model(game, tmp_path, models):        # noqa: F811
    """Её ошибка 10.12: «Анимация для другого скелета, ни одна кость не совпала» — .anim не хранит скелет.
    Движок сам находит модель проекта с этими костями («человек») и переносит клип на пони по цепочкам."""
    win = game
    (tmp_path / "Models").mkdir(exist_ok=True)
    (tmp_path / "Animations").mkdir(exist_ok=True)
    for name in ("Human", "Pony"):
        shutil.copy(models / f"{name}.glb", tmp_path / f"Models/{name}.glb")
    (tmp_path / "Animations/Kick.anim").write_text(kick_anim(rest_turn(models / "Human.glb", "LeftUpLeg")))
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    win.assets.place_model(tmp_path / "Models/Pony.glb", win.viewport.camera.target)
    item = win.doc.selection["scene"][0]
    win.inspector.add_component("Animator")
    win.doc.patch("x", "scene", item, ["components", "Animator", "Idle"], "Animations/Kick.anim")
    win.doc.patch("x", "scene", item, ["components", "Transform", "Scale"], [6, 6, 6])
    play(win)
    wait(lambda: red_height(win.game_view.image) > 0)
    heights = []
    for _ in range(16):
        pause(60)
        heights.append(red_height(win.game_view.image))
    assert not errors(win), errors(win)
    assert max(heights) > min(heights) * 1.3, heights

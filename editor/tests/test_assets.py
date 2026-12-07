import json
import shutil
import struct
import subprocess
import zlib

import pytest
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QColor, QVector3D

from pg_editor.core import presets, schema, shapes, transforms as tf
from pg_editor.scene.camera import OrbitCamera, Projector
from test_engine import built, is_red, real, shoot, wait  # noqa: F401
from test_prefabs import project  # noqa: F401
from test_tools import place, screen

blender = pytest.mark.skipif(not shutil.which("blender"), reason="нет Blender")
CUBE = "".join(f"v {x} {y} {z}\n" for x in (0, 2) for y in (0, 4) for z in (0, 2)) + \
    "f 1 2 4 3\nf 5 7 8 6\nf 1 5 6 2\nf 3 4 8 7\nf 1 3 7 5\nf 2 6 8 4\n"


def png(path, color):
    """Крошечная одноцветная картинка."""
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    rows = b"".join(b"\0" + bytes(color) * 4 for _ in range(4))
    path.parent.mkdir(exist_ok=True)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", 4, 4, 8, 2, 0, 0, 0))
                     + chunk(b"IDAT", zlib.compress(rows)) + chunk(b"IEND", b""))


def show(engine, folder, **mesh):
    item = presets.make(engine.doc, "cube")
    item["components"]["Transform"]["Position"] = [0, 1, 0]
    item["components"]["MeshRenderer"].update(Color="#ffffff", **mesh)
    sky = presets.make(engine.doc, "sky")
    engine.project = str(folder)
    engine.doc.reset({"scene": {"a": item, "s": sky}})
    return shoot(engine, OrbitCamera())


CENTRE = QPointF(200, 150)


@built
def test_texture_and_material_on_object(real, tmp_path):        # noqa: F811
    png(tmp_path / "Textures/red.png", (255, 0, 0))
    values = {**schema.defaults(schema.MATERIAL), "Texture": "Textures/red.png"}
    (tmp_path / "Red.pgmat").write_text(json.dumps(values))
    assert not is_red(show(real, tmp_path), CENTRE)
    assert is_red(show(real, tmp_path, Material="Red.pgmat"), CENTRE)
    # правка материала видна сразу, до сохранения
    real.doc.data["materials"]["Red.pgmat"] = values
    real.doc.patch("x", "materials", "Red.pgmat", ["Texture"], "")
    assert not is_red(shoot(real, OrbitCamera(), 2), CENTRE)
    real.doc.undo.undo()
    assert is_red(shoot(real, OrbitCamera(), 2), CENTRE)


@built
def test_resaved_texture_is_reloaded(real, tmp_path):           # noqa: F811
    import os
    png(tmp_path / "Textures/a.png", (0, 0, 255))
    (tmp_path / "M.pgmat").write_text(json.dumps({"Color": "#ffffff", "Texture": "Textures/a.png"}))
    assert not is_red(show(real, tmp_path, Material="M.pgmat"), CENTRE)
    png(tmp_path / "Textures/a.png", (255, 0, 0))
    os.utime(tmp_path / "Textures/a.png", (1, 1))
    real.refresh_files()
    assert is_red(shoot(real, OrbitCamera(), 2), CENTRE)


@built
@pytest.mark.parametrize("name,data", [("x.glb", b"junk"), ("x.glb", b""), ("../out.glb", None), ("none.glb", None), ("x.pgmat", b"[]"), ("x.pgmat", b"junk")])
def test_bad_files_do_not_crash(real, tmp_path, name, data):    # noqa: F811
    if data is not None:
        (tmp_path / name).write_bytes(data)
    field = "Model" if name.endswith("glb") else "Material"
    image = show(real, tmp_path, **{field: name})
    assert QColor(image.pixel(CENTRE.toPoint())).lightness() > 20        # вместо модели — обычный куб


@blender
@built
@pytest.mark.parametrize("kind", ["obj", "fbx", "blend"])
def test_drop_foreign_model_into_scene(project, real, tmp_path, kind):   # noqa: F811
    """Бросили OBJ, FBX или BLEND — Blender сделал .glb, модель стоит в сцене, размеры верны."""
    win = project
    (tmp_path / "Models").mkdir(exist_ok=True)
    obj = tmp_path / "box.obj"
    obj.write_text(CUBE)
    source = tmp_path / f"Models/box.{kind}"
    if kind == "obj":
        obj.replace(source)
    else:
        save = f"bpy.ops.export_scene.fbx(filepath={str(source)!r})" if kind == "fbx" else f"bpy.ops.wm.save_as_mainfile(filepath={str(source)!r})"
        subprocess.run(["blender", "--background", "--factory-startup", "--python-expr",
                        f"import bpy; bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.wm.obj_import(filepath={str(obj)!r}); {save}"],
                       check=True, capture_output=True, timeout=60)
    assert source.exists()
    n = len(win.doc.data["scene"])
    win.assets.drop(str(source), QVector3D(1, 0, 1), QPointF())
    wait(lambda: not win.assets.converter.busy, 60000)
    assert len(win.doc.data["scene"]) == n + 1
    new = win.doc.selection["scene"][0]
    assert win.doc.data["scene"][new]["components"]["MeshRenderer"]["Model"] == "Models/box.glb"
    assert win.doc.data["scene"][new]["components"]["Transform"]["Position"] == [1, 0, 1]
    # движок её читает и сообщает размеры
    told = []
    real.model.connect(told.append)
    real.project = str(tmp_path)
    real.doc.reset({"scene": {"m": win.doc.copy("scene", new), "s": presets.make(real.doc, "sky")}})
    shoot(real, OrbitCamera(), 1)
    size = sorted(round(b - a, 2) for a, b in zip(told[0]["min"], told[0]["max"]))
    assert size == [2, 2, 4]


def test_model_box_is_used_for_click_and_ground(win):
    shapes.learn_model("m.glb", [-1, 0, -1], [1, 4, 1])           # точка опоры внизу, как у персонажей
    i = place(win, "cube", 0, 5, 0)
    win.doc.patch("x", "scene", i, ["components", "MeshRenderer", "Model"], "m.glb")
    assert abs(tf.half_height(win.doc.data["scene"], i)) < 1e-5
    win.viewport.camera.target = QVector3D(0, 5, 0)
    assert win.viewport.context.pick(screen(win, QVector3D(0, 8.5, 0))) == i
    assert win.viewport.context.pick(screen(win, QVector3D(0, 2, 0))) != i


def test_material_lives_in_its_own_file(project, tmp_path):     # noqa: F811
    win = project
    win.assets.new_material(tmp_path / "Materials")
    key = win.doc.selection["materials"][0]
    assert (tmp_path / key).exists() and win.inspector.section == "materials"
    editor = next(e for p, e in win.inspector.editors if p[-1] == "Roughness")
    editor.box.setValue(.25)
    assert win.doc.data["materials"][key]["Roughness"] == .25 and win.isWindowModified()
    assert json.loads((tmp_path / key).read_text())["Roughness"] == .6       # пока не сохранили
    win.workspace.save()
    assert json.loads((tmp_path / key).read_text())["Roughness"] == .25
    assert "materials" not in json.loads((tmp_path / "Scenes/Main.pgscene").read_text())
    i = place(win, "cube", 0, .5, 0)
    assert win.inspector.section == "scene"
    win.viewport.camera.target = QVector3D(0, .5, 0)
    win.assets.drop(str(tmp_path / key), None, screen(win, QVector3D(0, .5, 0)))
    assert win.doc.data["scene"][i]["components"]["MeshRenderer"]["Material"] == key
    shown = {f.name for form, e, f, _p in win.inspector.rows if form.isRowVisible(e)}
    assert "Color" not in shown and "Material" in shown          # цвет теперь в материале
    bad = tmp_path / "bad.pgmat"
    bad.write_text("мусор")
    win.assets.open_material(bad)
    assert win.told


def test_file_field_accepts_only_project_files(project, tmp_path):      # noqa: F811
    win = project
    place(win, "cube", 0, .5, 0)
    editor = next(e for p, e in win.inspector.editors if p[-1] == "Model")
    for wrong in ("/etc/passwd", str(tmp_path / "a.txt"), str(tmp_path.parent / "x.glb")):
        assert not editor._use(wrong)
    assert editor._use(str(tmp_path / "Models/a.glb"))
    i = win.doc.selection["scene"][0]
    assert win.doc.data["scene"][i]["components"]["MeshRenderer"]["Model"] == "Models/a.glb"

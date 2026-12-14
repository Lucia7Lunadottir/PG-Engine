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


def checker(path):
    """Шахматка 2×2, красная и синяя: растянутая на куб, она показывает, сглажена картинка или по пикселям."""
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    cells = ((255, 0, 0), (0, 0, 255))
    rows = b"".join(b"\0" + bytes(cells[(x + y) % 2]) + bytes(cells[(x + y + 1) % 2]) for x, y in ((0, 0), (1, 0)))
    path.parent.mkdir(exist_ok=True)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", 2, 2, 8, 2, 0, 0, 0))
                     + chunk(b"IDAT", zlib.compress(rows)) + chunk(b"IEND", b""))


def mixed(image):
    """Сколько точек — яркая смесь красного и синего (сглаженный край клеток); пол и небо не в счёт."""
    found = 0
    for x in range(0, image.width(), 2):
        for y in range(0, image.height(), 2):
            c = QColor(image.pixel(x, y))
            found += c.red() > 70 and c.blue() > 70 and c.green() < 0.5 * min(c.red(), c.blue())
    return found


def switches(image, y=165):
    """Сколько раз по строке кадра красное сменяется синим и обратно: плитка по кругу даёт больше клеток, край — меньше."""
    colors = []
    for x in range(image.width()):
        c = QColor(image.pixel(x, y))
        if max(c.red(), c.blue()) > 70 and c.green() < 60:
            colors.append("r" if c.red() > c.blue() else "b")
    return sum(a != b for a, b in zip(colors, colors[1:]))


def close():
    """Камера вплотную к кубу: клетки картинки крупные, видно, как сглажен их край."""
    camera = OrbitCamera()
    camera.distance = 3.5
    return camera


@built
def test_texture_settings_pixel_filter_and_meta(real, tmp_path):        # noqa: F811
    """Её 14.12, настройки картинок как Texture Import Settings: Filter = Pixel — клетки без смешанного края,
    правка видна сразу; сохранили — настройки в паспорте .meta картинки, при открытии читаются оттуда."""
    from pg_editor.core.assets.asset_files import MaterialFiles
    checker(tmp_path / "Textures/check.png")
    values = {**schema.defaults(schema.MATERIAL), "Texture": "Textures/check.png"}
    (tmp_path / "Check.pgmat").write_text(json.dumps(values))
    show(real, tmp_path, Material="Check.pgmat")
    first = shoot(real, close(), 2)
    smooth = mixed(first)
    files = MaterialFiles()
    files.open_project(tmp_path)
    key = files.open_texture(real.doc, tmp_path / "Textures/check.png")
    assert real.doc.data["textures"][key] == {"Type": "Default", "MaxSize": "8192", "Filter": "Smooth", "Wrap": "Repeat"}
    real.doc.patch("x", "textures", key, ["Filter"], "Pixel")
    second = shoot(real, close(), 2)
    pixel = mixed(second)
    assert smooth > 40 and pixel * 5 < smooth, (smooth, pixel)
    real.doc.data["materials"]["Check.pgmat"] = values
    real.doc.patch("x", "materials", "Check.pgmat", ["Tiling"], 2)          # картинка дважды по стороне
    repeat = switches(shoot(real, close(), 2))
    real.doc.patch("x", "textures", key, ["Wrap"], "Clamp")                 # за краем — тянется край, а не новая плитка
    clamp = switches(shoot(real, close(), 2))
    assert repeat > clamp, (repeat, clamp)
    files.save(real.doc)
    assert json.loads((tmp_path / "Textures/check.png.meta").read_text())["import"]["Filter"] == "Pixel"
    real.doc.data["textures"].clear()
    assert real.doc.data["textures"].get(files.open_texture(real.doc, tmp_path / "Textures/check.png"), {})["Filter"] == "Pixel"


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
    win.assets.open_settings(next((tmp_path / "Materials").glob("*.pgmat")))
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
    win.assets.open_settings(bad)
    assert win.told


def _drop_file(editor, path):
    from PyQt6.QtCore import QMimeData, Qt, QUrl
    from PyQt6.QtGui import QDropEvent
    mime = QMimeData()
    mime.setUrls([QUrl.fromLocalFile(str(path))])
    event = QDropEvent(QPointF(5, 5), Qt.DropAction.CopyAction, mime, Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier)
    editor.eventFilter(editor.button, event)
    return event.isAccepted()


def test_file_field_accepts_only_project_files(project, tmp_path):      # noqa: F811
    win = project
    place(win, "cube", 0, .5, 0)
    editor = next(e for p, e in win.inspector.editors if p[-1] == "Model")
    for wrong in ("/etc/passwd", str(tmp_path / "a.txt"), str(tmp_path.parent / "x.glb")):
        assert not _drop_file(editor, wrong)
    assert _drop_file(editor, str(tmp_path / "Models/a.glb"))
    i = win.doc.selection["scene"][0]
    assert win.doc.data["scene"][i]["components"]["MeshRenderer"]["Model"] == "Models/a.glb"


# --- импорт модели ---------------------------------------------------------------------------
@pytest.fixture(scope="module")
def painted_glb(tmp_path_factory):
    """Модель из Blender с двумя материалами, у одного картинка."""
    folder = tmp_path_factory.mktemp("glb")
    png(folder / "red.png", (255, 0, 0))
    script = f"""
import bpy
bpy.ops.wm.read_factory_settings(use_empty=True)
for n, (name, color) in enumerate((("Body", (0, 0, 1, 1)), ("Skin", (1, 1, 1, 1)))):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=64, ring_count=48, location=(n * 3, 0, 1))
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = next(x for x in m.node_tree.nodes if x.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = color; b.inputs["Roughness"].default_value = .3
    if name == "Skin":
        t = m.node_tree.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load({str(folder / "red.png")!r})
        m.node_tree.links.new(t.outputs["Color"], b.inputs["Base Color"])
    bpy.context.object.data.materials.append(m)
bpy.ops.export_scene.gltf(filepath={str(folder / "Pony.glb")!r}, export_format="GLB")
"""
    subprocess.run(["blender", "--background", "--factory-startup", "--python-expr", script], check=True, capture_output=True, timeout=60)
    return folder / "Pony.glb"


@blender
def test_model_from_file_manager_brings_materials_and_textures(project, tmp_path, painted_glb):      # noqa: F811
    win = project
    win.assets.drop(str(painted_glb), QVector3D(0, 0, 0), QPointF())
    assert (tmp_path / "Models/Pony.glb").exists()               # скопировалась в проект
    skin, body = (json.loads((tmp_path / f"Materials/Pony/{n}.pgmat").read_text()) for n in ("Skin", "Body"))
    assert skin["Texture"] == "Textures/Pony/Skin.png" and (tmp_path / skin["Texture"]).read_bytes()[:4] == b"\x89PNG"
    assert body["Color"] == "#0000ff" and abs(body["Roughness"] - .3) < .01 and body["Texture"] == ""
    meta = json.loads((tmp_path / "Models/Pony.glb.meta").read_text())
    links = meta["import"]["Materials"]
    assert len(meta["guid"]) == 32 and len(meta["contents"]["meshes"]) == 2
    assert links == {"#0": "Materials/Pony/Body.pgmat", "#1": "Materials/Pony/Skin.pgmat"}       # слот — номер в модели
    # повторный импорт правки человека не трогает
    (tmp_path / "Materials/Pony/Body.pgmat").write_text(json.dumps({**body, "Color": "#123456"}))
    win.workspace.show_project(tmp_path)
    win.assets.place_model(tmp_path / "Models/Pony.glb", QVector3D())
    assert json.loads((tmp_path / "Materials/Pony/Body.pgmat").read_text())["Color"] == "#123456"


@blender
@built
def test_editing_model_material_changes_picture(real, tmp_path, painted_glb):            # noqa: F811
    from pg_editor.core.assets import model_import
    (tmp_path / "Models").mkdir()
    shutil.copy(painted_glb, tmp_path / "Models/Pony.glb")
    model_import.import_model(tmp_path, tmp_path / "Models/Pony.glb")
    assert not is_red(show(real, tmp_path, Model="Models/Pony.glb"), CENTRE)             # синий шар
    key = "Materials/Pony/Body.pgmat"
    real.doc.data["materials"][key] = json.loads((tmp_path / key).read_text())
    real.doc.patch("x", "materials", key, ["Color"], "#ff0000")
    assert is_red(shoot(real, OrbitCamera(), 2), CENTRE)


def twins(painted, folder):
    """Та же модель, но оба материала названы одинаково — «Paint» (так бывает у моделей из других программ)."""
    data = painted.read_bytes()
    size = struct.unpack_from("<I", data, 12)[0]
    tree = json.loads(data[20:20 + size])
    for material in tree["materials"]:
        material["name"] = "Paint"
    text = json.dumps(tree).encode()
    text += b" " * (-len(text) % 4)
    rest = data[20 + size:]
    body = struct.pack("<II", len(text), 0x4E4F534A) + text + rest
    path = folder / "Twins.glb"
    path.write_bytes(struct.pack("<III", 0x46546C67, 2, 12 + len(body)) + body)
    return path


@blender
def test_same_named_materials_stay_separate_slots(tmp_path, painted_glb):
    """Её 14.12: имена материалов в модели могут повторяться — слот по номеру (как fileID), два файла, а не один."""
    from pg_editor.core.assets import mesh_materials, model_import
    (tmp_path / "Models").mkdir()
    model = twins(painted_glb, tmp_path / "Models")
    assert mesh_materials.parts_of(tmp_path, "Models/Twins.glb") == [("#0", "Paint"), ("#1", "Paint")]
    model_import.import_model(tmp_path, model)
    links = model_import.read_settings(model)["Materials"]
    assert set(links) == {"#0", "#1"} and links["#0"] != links["#1"]
    assert all((tmp_path / f).exists() for f in links.values())
    old = {"Paint": "Gold.pgmat", "Other": "x.pgmat"}                    # запись до 14.12 — по имени
    assert mesh_materials.keyed(old, [("#0", "Paint"), ("#1", "Paint")]) == {"#0": "Gold.pgmat", "#1": "Gold.pgmat", "Other": "x.pgmat"}


@blender
@built
def test_slot_by_number_paints_only_its_part(real, tmp_path, painted_glb):               # noqa: F811
    """Слот «#1» красит только второй шар, «#0» — первый; старая запись по имени «Paint» красит оба, как раньше."""
    (tmp_path / "Models").mkdir()
    twins(painted_glb, tmp_path / "Models")
    values = {**schema.defaults(schema.MATERIAL), "Color": "#ff0000"}
    (tmp_path / "Red.pgmat").write_text(json.dumps(values))
    assert not is_red(show(real, tmp_path, Model="Models/Twins.glb", Materials={"#1": "Red.pgmat"}), CENTRE)
    assert is_red(show(real, tmp_path, Model="Models/Twins.glb", Materials={"#0": "Red.pgmat"}), CENTRE)
    assert is_red(show(real, tmp_path, Model="Models/Twins.glb", Materials={"Paint": "Red.pgmat"}), CENTRE)


@blender
@built
def test_model_settings_scale_and_lod(real, tmp_path, painted_glb):                      # noqa: F811
    from pg_editor.core.assets import model_import
    (tmp_path / "Models").mkdir()
    shutil.copy(painted_glb, tmp_path / "Models/Pony.glb")
    model_import.import_model(tmp_path, tmp_path / "Models/Pony.glb")
    key, told = "Models/Pony.glb", []
    real.model.connect(told.append)
    show(real, tmp_path, Model=key)
    real.doc.data["models"][key] = model_import.read_settings(tmp_path / key)
    real.doc.patch("x", "models", key, ["Scale"], 3.0)
    shoot(real, OrbitCamera(), 2)
    height = [m["max"][1] - m["min"][1] for m in told]
    assert abs(height[-1] / height[0] - 3) < .01
    # далеко и близко, туда и обратно: не падает и модель на месте
    camera = OrbitCamera()
    for distance in (4, 40, 300, 12, 900, 12):
        camera.distance = float(distance)
        image = shoot(real, camera, 2)
    assert QColor(image.pixel(200, 150)).blue() > 40
    for levels in (0, 5):
        real.doc.patch("x", "models", key, ["LodLevels"], levels)
        shoot(real, camera, 2)


def test_texture_on_object_makes_material(project, tmp_path):    # noqa: F811
    win = project
    outside = tmp_path.parent / f"{tmp_path.name}-desk"
    png(outside / "Grass.png", (0, 255, 0))
    cube = place(win, "cube", 0, .5, 0)
    win.viewport.camera.target = QVector3D(0, .5, 0)
    win.assets.drop(str(outside / "Grass.png"), None, screen(win, QVector3D(0, .5, 0)))
    material = win.doc.data["scene"][cube]["components"]["MeshRenderer"]["Material"]
    assert material == "Materials/Grass.pgmat"
    assert json.loads((tmp_path / material).read_text())["Texture"] == "Textures/Grass.png"
    win.doc.undo.undo()
    assert win.doc.data["scene"][cube]["components"]["MeshRenderer"]["Material"] == ""
    shutil.rmtree(outside)


def test_files_dropped_into_project_panel_are_copied(project, tmp_path):                 # noqa: F811
    from PyQt6.QtCore import QMimeData, Qt, QUrl
    from PyQt6.QtGui import QDropEvent
    win = project
    outside = tmp_path.parent / f"{tmp_path.name}-desk"
    png(outside / "A.png", (1, 2, 3))
    win.files.enter(tmp_path / "Textures")
    mime = QMimeData()
    mime.setUrls([QUrl.fromLocalFile(str(outside / "A.png"))])
    for _ in range(2):                                           # второй раз не затирает, а даёт новое имя
        drop = QDropEvent(QPointF(400, 300), Qt.DropAction.CopyAction, mime, Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier)
        assert win.files.drops.eventFilter(win.files.tiles.viewport(), drop)
    assert sorted(p.name for p in (tmp_path / "Textures").iterdir()) == ["A 2.png", "A.png"]
    assert (outside / "A.png").exists()                          # исходник остался на месте
    shutil.rmtree(outside)


@blender
def test_click_on_model_shows_its_settings(project, tmp_path, painted_glb):              # noqa: F811
    win = project
    win.assets.bring_all([str(painted_glb)], str(tmp_path / "Models"))
    win.files.picked.emit(str(tmp_path / "Models/Pony.glb"))
    assert win.inspector.section == "models"
    next(e for p, e in win.inspector.editors if p[-1] == "Scale").box.setValue(2)
    win.workspace.save()
    saved = json.loads((tmp_path / "Models/Pony.glb.meta").read_text())["import"]
    assert saved["Scale"] == 2 and "#0" in saved["Materials"]           # слот Body — материал №0


@pytest.mark.parametrize("data", [b"", b"junk" * 10, struct.pack("<III", 0x46546C67, 2, 20) + struct.pack("<II", 4, 0x4E4F534A) + b"{}  "])
def test_bad_glb_is_survived(project, tmp_path, data):           # noqa: F811
    (tmp_path / "Models/bad.glb").write_bytes(data)
    project.workspace.show_project(tmp_path)
    project.assets.place_model(tmp_path / "Models/bad.glb", QVector3D())


@blender
@built
def test_model_is_found_when_folder_ends_with_slash(real, tmp_path, painted_glb):        # noqa: F811
    """Из-за лишней черты движок не видел ни одного файла проекта, и модель становилась кубом."""
    (tmp_path / "Models").mkdir()
    shutil.copy(painted_glb, tmp_path / "Models/Pony.glb")
    told = []
    real.model.connect(told.append)
    show(real, f"{tmp_path}/", Model="Models/Pony.glb")
    assert told


def test_file_from_outside_is_copied_when_dropped_on_a_field(win, tmp_path):
    """Бросили на поле файл с рабочего стола — он лёг в проект, а в поле путь внутри проекта."""
    from PyQt6.QtCore import QEvent, QMimeData, QPointF, Qt, QUrl
    from PyQt6.QtGui import QDragMoveEvent, QDropEvent
    from pg_editor.core import presets
    home = tmp_path / "project"
    home.mkdir()
    win.workspace.make_project(home)
    png(tmp_path / "far.png", (9, 9, 9))
    item = presets.create(win.doc, "ui_image")
    editor = next(e for p, e in win.inspector.editors if p[-1] == "Sprite")
    mime = QMimeData()
    mime.setUrls([QUrl.fromLocalFile(str(tmp_path / "far.png"))])
    arguments = QPointF(5, 5), Qt.DropAction.CopyAction, mime, Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier
    move = QDragMoveEvent(QPointF(5, 5).toPoint(), *arguments[1:])
    editor.eventFilter(editor.button, move)
    assert move.isAccepted() and not list(home.rglob("far.png"))          # пока только несут, ничего не копируется
    editor.eventFilter(editor.button, QDropEvent(*arguments, QEvent.Type.Drop))
    assert win.doc.data["scene"][item]["components"]["Image"]["Sprite"] == "Textures/far.png" and (home / "Textures/far.png").exists()


# --- слоты материалов и материалы прямо в «Свойствах» объекта ---------------------------------------
def block(win, key, name):
    """Поле материала под компонентами объекта."""
    return next(e for card in win.inspector.materials.cards if card.key == key for part in card.fields for p, e in part.editors if p[-1] == name)


def slots_of(win):
    return next(e for p, e in win.inspector.editors if p[-1] == "Materials")


@blender
def test_model_shows_all_its_materials(project, tmp_path, painted_glb):  # noqa: F811
    win = project
    win.assets.drop(str(painted_glb), QVector3D(0, 0, 0), QPointF())
    pony = win.doc.selection["scene"][0]
    editor = slots_of(win)
    assert {n: s.button.text() for n, s in editor.slots.items()} == {"#0": "Body.pgmat", "#1": "Skin.pgmat"}         # не пусто, хотя объект ничего не менял
    material = next(e for p, e in win.inspector.editors if p[-1] == "Material")
    assert not material.isVisibleTo(win.inspector)               # один общий слот тут только путал бы
    body, skin = "Materials/Pony/Body.pgmat", "Materials/Pony/Skin.pgmat"
    assert [c.key for c in win.inspector.materials.cards] == [body, skin]
    first, second = win.inspector.materials.cards                # несколько материалов: свёрнуты, и каждый открывается сам по себе
    assert first.body.isHidden() and second.body.isHidden()
    second.arrow.click()
    assert first.body.isHidden() and not second.body.isHidden()
    win.doc.select("scene", [])
    win.doc.select("scene", [pony])
    assert [c.body.isHidden() for c in win.inspector.materials.cards] == [True, False]           # выбор помнится
    (tmp_path / "Gold.pgmat").write_text('{"Color": "#ffcc00"}')
    editor.slots["#0"].edited.emit("Gold.pgmat")
    assert win.doc.data["scene"][pony]["components"]["MeshRenderer"]["Materials"] == {"#0": "Gold.pgmat"}
    assert slots_of(win).slots["#0"].button.text() == "Gold.pgmat" and [c.key for c in win.inspector.materials.cards] == ["Gold.pgmat", skin]
    slots_of(win).slots["#0"].edited.emit("")                  # убрали — снова как у модели
    assert win.doc.data["scene"][pony]["components"]["MeshRenderer"]["Materials"] == {} and slots_of(win).slots["#0"].button.text() == "Body.pgmat"
    win.doc.patch("x", "scene", pony, ["components", "MeshRenderer", "Material"], "Gold.pgmat")    # общий материал: виден, чтобы его можно было убрать
    assert next(e for p, e in win.inspector.editors if p[-1] == "Material").isVisibleTo(win.inspector) and {s.button.text() for s in slots_of(win).slots.values()} == {"Gold.pgmat"}


def test_material_is_edited_right_on_the_object(project, tmp_path):     # noqa: F811
    win = project
    (tmp_path / "Red.pgmat").write_text('{"Color": "#ff0000", "Roughness": 0.5}')
    cube = place(win, "cube", 0, 0, 0)
    assert not win.inspector.materials.cards and not slots_of(win).isVisibleTo(win.inspector)
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "Red.pgmat")
    block(win, "Red.pgmat", "Roughness").edited.emit(.1)
    assert win.doc.data["materials"]["Red.pgmat"]["Roughness"] == .1 and win.inspector.section == "scene" and win.inspector.ids == [cube]
    win.doc.undo.undo()
    assert win.doc.data["materials"]["Red.pgmat"]["Roughness"] == .5 and block(win, "Red.pgmat", "Roughness").box.value() == .5
    block(win, "Red.pgmat", "Roughness").edited.emit(.2)
    win.workspace.save()
    assert json.loads((tmp_path / "Red.pgmat").read_text())["Roughness"] == .2
    (tmp_path / "Bad.pgmat").write_text("junk")
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "Bad.pgmat")
    assert not win.inspector.materials.cards
    other = place(win, "cube", 1, 0, 0)                          # двое сразу: материалы могут быть разные, не показываем
    win.doc.select("scene", [cube, other])
    assert win.inspector.materials is None


@blender
@built
def test_slot_repaints_only_its_part(real, tmp_path, painted_glb):      # noqa: F811
    import shutil as files
    from pg_editor.core.assets import model_import
    (tmp_path / "Models").mkdir()
    files.copy(painted_glb, tmp_path / "Models/Pony.glb")
    model_import.import_model(tmp_path, tmp_path / "Models/Pony.glb")
    (tmp_path / "Green.pgmat").write_text(json.dumps({"Color": "#00ff00", "Style": "Unlit"}))

    def greens(**mesh):
        image = show(real, tmp_path, Model="Models/Pony.glb", **mesh)
        return sum((c := image.pixelColor(x, y)).green() > 150 > 2 * c.red() for x in range(0, 400, 2) for y in range(0, 300, 2))
    none, one, both = greens(), greens(Materials={"Body": "Green.pgmat"}), greens(Material="Green.pgmat")
    assert none == 0 < one < both, (none, one, both)
    assert greens(Material="Green.pgmat", Materials={"Body": "Materials/Pony/Body.pgmat"}) < both


def test_material_shader_is_one_list(project, tmp_path):          # noqa: F811
    """Шейдер материала — один список: встроенные и шейдеры проекта; выбор пишет Shader и Style одной правкой, остальное не трогает."""
    win = project
    (tmp_path / "Red.pgmat").write_text('{"Color": "#ff0000", "Roughness": 0.5}')
    (tmp_path / "Shaders").mkdir()
    (tmp_path / "Shaders/Glow.pgshader").write_text('{"format": 1, "nodes": {}}')
    win.assets.open_settings(tmp_path / "Red.pgmat")
    card = next(c for c in win.inspector.cards if c.group.title == "Material")
    names = [card.shader.itemText(i) for i in range(card.shader.count())]
    assert "Glow" in names and any(n.startswith("Toon") for n in names)
    count = win.doc.undo.count()
    card.shader.lineEdit().setText("gl")                         # поиск: напечатали часть имени
    card.shader.completer().setCompletionPrefix("gl")
    assert card.shader.completer().completionCount() == 1
    card.shader.completer().activated[str].emit("Glow")
    assert win.doc.data["materials"]["Red.pgmat"]["Shader"] == "Shaders/Glow.pgshader"
    toon = next(i for i in range(card.shader.count()) if card.shader.itemText(i).startswith("Toon"))
    card = next(c for c in win.inspector.cards if c.group.title == "Material")
    card.shader.picked.emit(toon)
    record = win.doc.data["materials"]["Red.pgmat"]
    assert record["Shader"] == "" and record["Style"] == "Toon" and record["Roughness"] == .5
    assert win.doc.undo.count() == count + 2                         # каждый выбор — одна отмена


@pytest.fixture(scope="module")
def bare_trunk_glb(tmp_path_factory):
    """Как сосна из FBX: крона с материалом, ствол (узел Trunk) — без материала вовсе."""
    folder = tmp_path_factory.mktemp("glb")
    script = f"""
import bpy
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.mesh.primitive_uv_sphere_add(location=(0, 0, 3)); crown = bpy.context.object; crown.name = "Crown"
m = bpy.data.materials.new("Needles"); crown.data.materials.append(m)
bpy.ops.mesh.primitive_cylinder_add(radius=.6, depth=2.5, location=(0, 0, 0)); bpy.context.object.name = "Trunk"
bpy.ops.export_scene.gltf(filepath={str(folder / "Tree.glb")!r}, export_format="GLB")
"""
    subprocess.run(["blender", "--background", "--factory-startup", "--python-expr", script], check=True, capture_output=True, timeout=60)
    return folder / "Tree.glb"


@blender
@built
def test_part_without_material_gets_a_slot(real, tmp_path, bare_trunk_glb):        # noqa: F811
    """Её 12.12: «MeshRenderer не показывает материалы правильно — не смогла настроить деревья»: у ствола без материала не было
    слота, покрасить его было нельзя. Слот — по имени узла, движок такой понимает."""
    from pg_editor.core.assets import mesh_materials
    (tmp_path / "Models").mkdir()
    shutil.copy(bare_trunk_glb, tmp_path / "Models/Tree.glb")
    mesh = {"Model": "Models/Tree.glb"}
    assert [s.name for s in mesh_materials.slots(real.doc, tmp_path, mesh)] == ["Needles", "Trunk"]
    (tmp_path / "Red.pgmat").write_text(json.dumps({**schema.defaults(schema.MATERIAL), "Color": "#ff0000"}))
    assert not is_red(show(real, tmp_path, Model="Models/Tree.glb"), CENTRE)
    assert is_red(show(real, tmp_path, Model="Models/Tree.glb", Materials={"Trunk": "Red.pgmat"}), CENTRE)    # ствол покрасился


@built
def test_emission_map_glows_with_its_picture(real, tmp_path):        # noqa: F811
    """Её 12.12: «для Emission в базовом шейдере не хватает текстуры» — EmissionMap × цвет Emission."""
    png(tmp_path / "Textures/glow.png", (255, 0, 0))
    glow = {**schema.defaults(schema.MATERIAL), "Color": "#000000", "Emission": "#ffffff", "EmissionPower": 3}
    (tmp_path / "White.pgmat").write_text(json.dumps(glow))
    (tmp_path / "Red.pgmat").write_text(json.dumps({**glow, "EmissionMap": "Textures/glow.png"}))
    assert not is_red(show(real, tmp_path, Material="White.pgmat"), CENTRE)          # без картинки — светится белым
    assert is_red(show(real, tmp_path, Material="Red.pgmat"), CENTRE)                # с картинкой — её цветом


@blender
@built
def test_extract_materials_from_a_model(real, tmp_path, bare_trunk_glb):        # noqa: F811
    """Её 12.12: «если перейти к модели, там нет функции импортировать материал из модели» (сосна из Unity: паспорт есть,
    материалов нет). «Достать материалы» — как Extract Materials: файлы .pgmat, и ствол без материала тоже."""
    from pg_editor.core.assets import model_import
    from pg_editor.panels.inspector.model_contents import ExtractMaterials
    (tmp_path / "Models").mkdir()
    shutil.copy(bare_trunk_glb, tmp_path / "Models/Tree.glb")
    model_import.write_settings(tmp_path / "Models/Tree.glb", model_import.read_settings(tmp_path / "Models/Tree.glb"))     # как после переноса: паспорт без материалов
    real.doc.data["models"]["Models/Tree.glb"] = model_import.read_settings(tmp_path / "Models/Tree.glb")
    ExtractMaterials(real.doc, tmp_path, "Models/Tree.glb").click()
    links = real.doc.data["models"]["Models/Tree.glb"]["Materials"]
    assert links == {"#0": "Materials/Tree/Needles.pgmat", "Trunk": "Materials/Tree/Trunk.pgmat"}        # ствол без материала — по узлу
    trunk = tmp_path / "Materials/Tree/Trunk.pgmat"
    trunk.write_text(json.dumps({**json.loads(trunk.read_text()), "Color": "#ff0000"}))      # поправила материал ствола
    assert is_red(show(real, tmp_path, Model="Models/Tree.glb"), CENTRE)                    # и ствол стал красным


@blender
@built
def test_model_material_is_shared_by_all_its_objects(real, tmp_path, bare_trunk_glb):        # noqa: F811
    """Её 12.12: «встроить материал, как в Unity, чтобы был единый материал в слотах у разных моделей» (Remap Materials)."""
    from pg_editor.core.assets import model_import
    from pg_editor.panels.inspector.model_contents import ModelMaterials
    from pg_editor.widgets.reference_fields import FileEditor
    (tmp_path / "Models").mkdir()
    shutil.copy(bare_trunk_glb, tmp_path / "Models/Tree.glb")
    real.doc.data["models"]["Models/Tree.glb"] = model_import.read_settings(tmp_path / "Models/Tree.glb")
    (tmp_path / "Red.pgmat").write_text(json.dumps({**schema.defaults(schema.MATERIAL), "Color": "#ff0000"}))
    page = ModelMaterials(real.doc, tmp_path, "Models/Tree.glb")
    trunk = [e for e in page.findChildren(FileEditor)][1]                   # строки: Needles, Trunk
    trunk.edited.emit("Red.pgmat")
    assert real.doc.data["models"]["Models/Tree.glb"]["Materials"]["Trunk"] == "Red.pgmat"
    models = real.doc.data["models"]
    item = presets.make(real.doc, "cube")
    item["components"]["Transform"]["Position"] = [0, 1, 0]
    item["components"]["MeshRenderer"].update(Model="Models/Tree.glb")
    real.project = str(tmp_path)
    real.doc.reset({"scene": {"a": item, "s": presets.make(real.doc, "sky")}, "models": models})
    assert is_red(shoot(real, OrbitCamera()), CENTRE)                        # ствол — материалом модели

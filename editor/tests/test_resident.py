"""Resident Drawer: копии, которые давно стоят, рисует сама видеокарта. Но стоит их тронуть — картинка обязана измениться."""
import base64
import json

import numpy
import pytest
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QVector3D

from pg_editor.core import presets
from pg_editor.core.document import Document
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, is_red, real, scene, shoot, wait  # noqa: F401

SETTLED = 75            # кадров: к этому времени все осели
COUNT = 200


def red_box(path):
    """Красный куб 2 м."""
    x, y, z = numpy.meshgrid([-1, 1], [-1, 1], [-1, 1], indexing="ij")
    points = numpy.stack([x, y, z], -1).reshape(-1, 3).astype("<f4")
    faces = numpy.array([0, 1, 3, 0, 3, 2, 4, 6, 7, 4, 7, 5, 0, 4, 5, 0, 5, 1, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 5, 7, 1, 7, 3], "<u2")
    raw = points.tobytes() + points.tobytes() + faces.tobytes()
    path.write_text(json.dumps({
        "asset": {"version": "2.0"}, "scene": 0, "scenes": [{"nodes": [0]}], "nodes": [{"mesh": 0}],
        "materials": [{"pbrMetallicRoughness": {"baseColorFactor": [1, 0, 0, 1], "metallicFactor": 0}}],
        "meshes": [{"primitives": [{"attributes": {"POSITION": 0, "NORMAL": 1}, "indices": 2, "material": 0}]}],
        "buffers": [{"byteLength": len(raw), "uri": "data:application/octet-stream;base64," + base64.b64encode(raw).decode()}],
        "bufferViews": [{"buffer": 0, "byteLength": 96}, {"buffer": 0, "byteOffset": 96, "byteLength": 96}, {"buffer": 0, "byteOffset": 192, "byteLength": 72}],
        "accessors": [{"bufferView": 0, "componentType": 5126, "count": 8, "type": "VEC3", "min": [-1] * 3, "max": [1] * 3},
                      {"bufferView": 1, "componentType": 5126, "count": 8, "type": "VEC3"}, {"bufferView": 2, "componentType": 5123, "count": 36, "type": "SCALAR"}]}))


@pytest.fixture
def crowd(real, tmp_path):      # noqa: F811
    """Один куб посередине кадра, остальные далеко за спиной камеры."""
    red_box(tmp_path / "Box.gltf")
    real.open_project(tmp_path)
    items, doc = scene(("sky", [0] * 3, [0] * 3, [1] * 3))["scene"], Document()
    for step in range(COUNT):
        item = presets.make(doc, "cube")
        item["components"]["MeshRenderer"]["Model"] = "Box.gltf"
        item["components"]["Transform"]["Position"] = [0, 1, 0] if step == 0 else [step % 20 * 5, 1, 300 + step // 20 * 5]
        items[f"c{step}"] = item
    real.doc.reset({"scene": items})
    real.camera = OrbitCamera()
    real.look = lambda frames=2: is_red(shoot(real, real.camera, frames), QPointF(200, 150))
    assert real.look(SETTLED)
    return real


def put(crowd, position, name="c0"):
    crowd.doc.patch("x", "scene", name, ["components", "Transform", "Position"], position)


@built
def test_moved(crowd):
    put(crowd, [0, 1, 400])
    assert not crowd.look()
    assert not crowd.look(SETTLED)          # осел на новом месте
    crowd.doc.undo.undo()
    assert crowd.look() and crowd.look(SETTLED)
    put(crowd, [0, 1, 400])
    put(crowd, [0, 1, 0], "c7")             # пришёл другой, тоже осевший
    assert crowd.look() and crowd.look(SETTLED)


@built
def test_hidden_and_deleted(crowd):
    crowd.doc.patch("x", "scene", "c0", ["active"], False)
    assert not crowd.look()
    crowd.doc.undo.undo()
    assert crowd.look() and crowd.look(SETTLED)
    crowd.doc.delete("x", "scene", ["c0"])
    assert not crowd.look()
    crowd.doc.undo.undo()
    assert crowd.look() and crowd.look(SETTLED)
    crowd.doc.delete("x", "scene", [f"c{step}" for step in range(1, COUNT)])
    assert crowd.look() and crowd.look(SETTLED)
    crowd.doc.delete("x", "scene", ["c0"])
    assert not crowd.look()


@built
def test_parent_child_and_selection(crowd):
    """Осевшему дали родителя и выделили: рамка и родитель заставляют Stride вспомнить о нём."""
    crowd.doc.edit("x", "scene", {"c1": {**crowd.doc.copy("scene", "c1"), "parent": "c0"}})
    assert crowd.look() and crowd.look(SETTLED)
    crowd.doc.select("scene", ["c0", "c5"])
    assert crowd.look(5)
    crowd.doc.select("scene", [])
    assert crowd.look(SETTLED)
    put(crowd, [0, 1, 400])
    assert not crowd.look()


@built
def test_camera_turns_away_and_back(crowd):
    home = crowd.camera.target
    crowd.camera.target = QVector3D(0, 0, -1000)
    assert not crowd.look()
    crowd.camera.target = home
    assert crowd.look()


@built
def test_model_file_changes(crowd, tmp_path):
    crowd.doc.patch("x", "scene", "c0", ["components", "MeshRenderer", "Model"], "")
    crowd.doc.patch("x", "scene", "c0", ["components", "MeshRenderer", "Color"], "#00ff00")
    assert not crowd.look()
    crowd.doc.undo.undo()
    crowd.doc.undo.undo()
    assert crowd.look() and crowd.look(SETTLED)


@built
def test_behind_wall_in_game(tmp_path):
    """Игра не рисует тех, кто за стеной, но стена исчезла — и они видны."""
    from pg_editor.engine.play import PlaySession
    red_box(tmp_path / "Box.gltf")
    doc = Document()
    items = scene(("sky", [0] * 3, [0] * 3, [1] * 3))["scene"]
    for step in range(COUNT):
        item = presets.make(doc, "cube")
        item["components"].pop("Collider")
        item["components"]["MeshRenderer"]["Model"] = "Box.gltf"
        item["components"]["Transform"]["Position"] = [step % 15 * 2.5 - 10, 1, -(step // 15) * 2.5]
        items[f"c{step}"] = item
    items["c0"]["components"]["Transform"]["Position"] = [0, 1, 0]
    wall = presets.make(doc, "cube")
    wall["components"]["Transform"] = {"Position": [0, 3, 4], "Rotation": [0, 0, 0], "Scale": [60, 60, .2]}
    doc.reset({"scene": {**items, "wall": wall}})
    game, frames = PlaySession(doc, "none", str(tmp_path)), []
    game.frame.connect(lambda image: frames.append(image.copy()))
    game.frames = frames
    game.start()
    try:
        wait(lambda: game.alive)
        look = lambda frames: is_red(shoot(game, OrbitCamera(), frames), QPointF(200, 150))      # noqa: E731
        assert not look(SETTLED)
        for _ in range(2):
            doc.patch("x", "scene", "wall", ["active"], False)
            assert look(4) and look(20)
            doc.patch("x", "scene", "wall", ["active"], True)
            assert not look(4) and not look(20)
    finally:
        game.stop()

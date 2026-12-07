"""Движок: настоящий (если собран) и поддельный — чтобы проверить падения."""
import sys
import textwrap

import pytest
from PyQt6.QtCore import QElapsedTimer, QPointF
from PyQt6.QtGui import QColor, QVector3D
from PyQt6.QtWidgets import QApplication

from helpers import pony
from pg_editor.core import presets
from pg_editor.core.document import Document
from pg_editor.engine import link, process
from pg_editor.scene.camera import OrbitCamera, Projector

built = pytest.mark.skipif(not process.HOST.exists(), reason="движок не собран: engine/build.sh")


def wait(condition, ms=15000):
    timer = QElapsedTimer()
    timer.start()
    while not condition():
        QApplication.processEvents()
        assert timer.elapsed() < ms, "не дождались"


def view(camera, w=400, h=300):
    e, t = camera.position(), camera.target
    return {"eye": [e.x(), e.y(), e.z()], "target": [t.x(), t.y(), t.z()], "fov": 60, "width": w, "height": h, "grid": False}


@pytest.fixture
def real():
    doc = Document()
    engine = link.EngineLink(doc)
    frames, lost = [], []
    engine.frame.connect(frames.append)
    engine.lost.connect(lost.append)
    engine.start()
    wait(lambda: engine.alive or lost)
    engine.frames, engine.lost_list = frames, lost
    yield engine
    engine.stop()
    assert not lost


def shoot(engine, camera, n=4, **size):
    for _ in range(n):              # первые кадры Stride ещё догружает шейдеры
        count = len(engine.frames)
        engine.request(**view(camera, **size))
        wait(lambda: len(engine.frames) > count)
    return engine.frames[-1]


def is_red(image, at):
    c = QColor(image.pixel(at.toPoint()))
    return c.red() > 60 and c.red() > 2 * max(c.green(), c.blue())


def scene(*items):
    doc = Document()
    result = {}
    for n, (preset, pos, rot, scale) in enumerate(items):
        item = presets.make(doc, preset)
        item["components"]["Transform"] = {"Position": pos, "Rotation": rot, "Scale": scale}
        if "MeshRenderer" in item["components"]:
            item["components"]["MeshRenderer"]["Color"] = "#ff0000"
        result[str(n)] = item
    return {"scene": result}


@built
def test_engine_and_editor_agree_where_things_are(real):
    """Точки внутри повёрнутого вытянутого бруска — красные, точки снаружи — нет."""
    pos, rot, scale = [1, 1.5, -1], [20, 35, 50], [3, .6, .6]
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", pos, rot, scale)))
    camera = OrbitCamera()
    image = shoot(real, camera)
    from pg_editor.core import transforms as tf
    matrix = tf.world_matrix(real.doc.data["scene"], "1")
    projector = Projector(camera, 400, 300)
    for x in (-.4, 0, .4):
        assert is_red(image, projector.point(matrix.map(QVector3D(x, 0, 0)))), x
    for p in (QVector3D(.75, 0, 0), QVector3D(-.75, 0, 0), QVector3D(0, 3, 0), QVector3D(0, -3, 0)):
        assert not is_red(image, projector.point(matrix.map(p)))


@built
def test_engine_follows_edits(real):
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", [0, 1, 0], [0] * 3, [1] * 3)))
    camera = OrbitCamera()
    centre = QPointF(200, 150)
    assert is_red(shoot(real, camera), centre)
    real.doc.patch("x", "scene", "1", ["active"], False)
    assert not is_red(shoot(real, camera, 1), centre)
    real.doc.undo.undo()
    assert is_red(shoot(real, camera, 1), centre)
    # ребёнок выключенного родителя, папки, удаление
    folder = presets.make_folder(real.doc, "F")
    real.doc.edit("x", "scene", {"f": folder, "1": {**real.doc.copy("scene", "1"), "parent": "f"}})
    assert is_red(shoot(real, camera, 1), centre)
    real.doc.patch("x", "scene", "f", ["active"], False)
    assert not is_red(shoot(real, camera, 1), centre)
    real.doc.patch("x", "scene", "f", ["active"], True)
    assert is_red(shoot(real, camera, 1), centre)
    real.doc.delete("x", "scene", ["f"])
    assert not is_red(shoot(real, camera, 1), centre)
    real.doc.undo.undo()
    assert is_red(shoot(real, camera, 1), centre)


@built
def test_engine_survives_every_preset_resize_and_bad_data(real):
    items = [(p, [0, 0, 0], [0] * 3, [1] * 3) for p in presets.PRESETS]
    real.doc.reset(scene(*items))
    for size in ({"w": 640, "h": 480}, {"w": 333, "h": 777}, {"w": 16, "h": 16}):
        image = shoot(real, OrbitCamera(), 2, **size)
        assert (image.width(), image.height()) == (size["w"], size["h"])
    real.send(type="change", entities={"x": {"components": {"MeshRenderer": {"Mesh": 5, "Color": None}, "Transform": []}}})
    real.send(type="nonsense")
    real.process.write(b"garbage\n")
    shoot(real, OrbitCamera(), 1)


@built
def test_sky_is_bright_and_blue(real):
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3)))
    camera = OrbitCamera()
    camera.pitch = -40.0
    c = QColor(shoot(real, camera).pixel(200, 60))
    assert c.blue() > 120 and c.blue() > c.red()


# --- поддельный движок ---------------------------------------------------------------------
def fake(tmp_path, code):
    path = tmp_path / "host.py"
    path.write_text("import sys, json\n" + textwrap.dedent(code))
    return link.EngineLink(Document(), host=path, program=sys.executable)


def test_missing_engine_is_reported(tmp_path):
    engine = link.EngineLink(Document(), host=tmp_path / "none.dll")
    lost = []
    engine.lost.connect(lost.append)
    engine.start()
    assert lost == ["engine.missing"]
    engine.request(width=1, height=1)
    engine.stop()


def test_crashing_engine_gives_up_after_restarts(tmp_path, monkeypatch):
    monkeypatch.setattr(link, "RESTART_DELAY", 10)
    engine = fake(tmp_path, "sys.exit(3)")
    lost = []
    engine.lost.connect(lost.append)
    engine.start()
    wait(lambda: "engine.crashed" in lost)
    assert lost == ["engine.restarting"] * link.MAX_RESTARTS + ["engine.crashed"]
    engine.stop()


def test_crash_between_frames_recovers(tmp_path, monkeypatch):
    monkeypatch.setattr(link, "RESTART_DELAY", 10)
    engine = fake(tmp_path, """
        print(json.dumps({"type": "ready"}), flush=True)
        for line in sys.stdin:
            m = json.loads(line)
            if m["type"] == "frame":
                if m["width"] == 13: sys.exit(1)
                open(sys.argv[1], "wb").write(bytes(m["width"] * m["height"] * 4))
                print(json.dumps({"type": "frame", "width": m["width"], "height": m["height"]}), flush=True)
    """)
    frames, ready = [], []
    engine.frame.connect(frames.append)
    engine.ready.connect(ready.append)
    engine.start()
    wait(lambda: engine.alive)
    engine.request(width=13, height=8)
    engine.request(width=8, height=8)
    wait(lambda: len(ready) == 2)
    engine.request(width=10, height=8)
    wait(lambda: frames)
    assert frames[-1].width() == 10
    engine.stop()


def test_many_requests_collapse_to_last(tmp_path):
    engine = fake(tmp_path, """
        print(json.dumps({"type": "ready"}), flush=True)
        for line in sys.stdin:
            m = json.loads(line)
            if m["type"] == "frame":
                open(sys.argv[1], "wb").write(bytes(m["width"] * m["height"] * 4))
                print(json.dumps({"type": "frame", "width": m["width"], "height": m["height"]}), flush=True)
    """)
    frames = []
    engine.frame.connect(frames.append)
    engine.start()
    wait(lambda: engine.alive)
    for w in range(10, 60):
        engine.request(width=w, height=4)
    wait(lambda: frames and frames[-1].width() == 59)
    assert len(frames) == 2
    engine.stop()
    assert not engine.memory.exists()


@built
def test_vulnerable_image_library_is_not_shipped():
    """ImageSharp исключён из движка нарочно: docs/PLAN.md."""
    assert not list(process.HOST.parent.glob("*ImageSharp*"))
    assert "ImageSharp" not in process.HOST.with_suffix(".deps.json").read_text()


@built
def test_grid_is_visible_light_and_spoils_nothing(real):
    """Сетка светлее земли под ней, а всё остальное с ней и без неё одинаково."""
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("light", [0, 5, 0], [-60, 20, 0], [1] * 3),
                         ("cube", [0, 1, 0], [0] * 3, [1] * 3)))
    camera = OrbitCamera()
    plain = shoot(real, camera)
    count = len(real.frames)
    for _ in range(3):
        real.request(**{**view(camera), "grid": True})
        wait(lambda: len(real.frames) > count)
        count = len(real.frames)
    gridded = real.frames[-1]
    assert is_red(gridded, QPointF(200, 150))
    lighter = darker = 0
    for y in range(300):
        for x in range(400):
            d = QColor(gridded.pixel(x, y)).lightness() - QColor(plain.pixel(x, y)).lightness()
            lighter += d > 8
            darker += d < -8
    assert lighter > 1000 and darker < lighter / 20, (lighter, darker)

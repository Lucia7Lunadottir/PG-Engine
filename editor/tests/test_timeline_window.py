"""Окно Timeline: файл, дорожки, клипы, правки и показ кадра в сцене."""
import json

from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QMouseEvent
from PyQt6.QtWidgets import QApplication

from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from pg_editor.widgets.timeline_view import NAMES, ROW, RULER
from test_engine import built, is_red, real, scene, shoot        # noqa: F401


def click(view, kind, x, y):
    at = QPointF(x, y)
    held = Qt.MouseButton.NoButton if kind == QMouseEvent.Type.MouseButtonRelease else Qt.MouseButton.LeftButton
    QApplication.sendEvent(view, QMouseEvent(kind, at, at, Qt.MouseButton.LeftButton, held, Qt.KeyboardModifier.NoModifier))


def test_make_edit_drag_undo(win, tmp_path):
    win.workspace.make_project(tmp_path)
    box = presets.create(win.doc, "cube")
    win.files.timeline_requested.emit(str(tmp_path))
    path = next(tmp_path.glob("*.pgtimeline"))
    panel, view = win.timeline, win.timeline.view
    panel.add_track("Tween")
    assert panel.model.tracks[0]["target"] == box                # дорожка — для выбранного объекта
    view.resize(900, 200)
    y = RULER + ROW / 2
    x = NAMES + 1.0 * view.scale                                  # первая секунда
    QApplication.sendEvent(view, QMouseEvent(QMouseEvent.Type.MouseButtonDblClick, QPointF(x, y), QPointF(x, y), Qt.MouseButton.LeftButton,
                                             Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier))
    clip = panel.model.tracks[0]["clips"][0]
    assert clip["start"] == 1.0 and clip["to"]["position"] == [0.0, 1.0, 0.0]
    panel._edit(0, 0, "position", [0.0, 5.0, 0.0])
    panel._edit(0, 0, "ease", "OutBack")
    saved = json.loads(path.read_text())
    assert saved["tracks"][0]["clips"][0]["to"]["position"] == [0.0, 5.0, 0.0] and saved["tracks"][0]["clips"][0]["ease"] == "OutBack"
    # тянем клип на секунду вправо
    middle = NAMES + 2.0 * view.scale
    click(view, QMouseEvent.Type.MouseButtonPress, middle, y)
    click(view, QMouseEvent.Type.MouseMove, middle + view.scale, y)
    click(view, QMouseEvent.Type.MouseButtonRelease, middle + view.scale, y)
    assert abs(json.loads(path.read_text())["tracks"][0]["clips"][0]["start"] - 2.0) < .06
    panel.undo()                                                  # перетаскивание — один шаг
    assert abs(json.loads(path.read_text())["tracks"][0]["clips"][0]["start"] - 1.0) < .06
    panel.actions.remove(0, 0)
    assert panel.model.tracks[0]["clips"] == []
    panel.undo()
    assert len(panel.model.tracks[0]["clips"]) == 1


@built
def test_scene_shows_the_moment_and_comes_back(real, tmp_path):   # noqa: F811
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", [0, 1, 0], [0] * 3, [1] * 3)))
    camera = OrbitCamera()
    centre = QPointF(200, 150)
    assert is_red(shoot(real, camera), centre)
    timeline = {"format": 1, "tracks": [{"id": "t", "type": "Tween", "target": "1", "clips": [{"start": 0, "length": 1, "ease": "Linear", "to": {"position": [0, 6, 0]}}]}]}
    real.send(type="timeline", timeline=timeline, time=2)
    assert not is_red(shoot(real, camera), centre)                # куб уехал вверх
    real.send(type="timeline", timeline=timeline, time=0)
    assert is_red(shoot(real, camera), centre)
    real.send(type="timeline", timeline=timeline, time=2)
    real.send(type="timeline")                                    # окно закрыли
    assert is_red(shoot(real, camera), centre)


def _form(panel):
    """Подпись → поле в «Свойствах» Timeline."""
    lay = panel.form_host.widget().layout()
    found = {}
    for i in range(lay.rowCount()):
        label, field = lay.itemAt(i, lay.ItemRole.LabelRole), lay.itemAt(i, lay.ItemRole.FieldRole)
        if label and field and field.widget():
            found[label.widget().text()] = field.widget()
    return found


def test_clip_fields_show_what_is_saved(win, tmp_path):
    """Её 12.12: «Timeline сбрасывает значение в Animation, когда берёшь и ставишь» — выбранная анимация записывалась в клип,
    а поле оставалось пустым; после переноса клипа Start в «Свойствах» оставался прежним."""
    win.workspace.make_project(tmp_path)
    presets.create(win.doc, "cube")
    win.files.timeline_requested.emit(str(tmp_path))
    panel, view = win.timeline, win.timeline.view
    panel.add_track("Animation")
    view.resize(900, 200)
    y, x = RULER + ROW / 2, NAMES + 1.0 * view.scale
    QApplication.sendEvent(view, QMouseEvent(QMouseEvent.Type.MouseButtonDblClick, QPointF(x, y), QPointF(x, y), Qt.MouseButton.LeftButton,
                                             Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier))
    _form(panel)["Clip"].edited.emit("Anims/Walk.anim")               # выбрала в окне поиска
    assert panel.model.tracks[0]["clips"][0]["clip"] == "Anims/Walk.anim"
    assert _form(panel)["Clip"].value == "Anims/Walk.anim"           # и поле это показывает
    middle = NAMES + 1.2 * view.scale
    click(view, QMouseEvent.Type.MouseButtonPress, middle, y)
    click(view, QMouseEvent.Type.MouseMove, middle + view.scale, y)
    click(view, QMouseEvent.Type.MouseButtonRelease, middle + view.scale, y)
    assert panel.model.tracks[0]["clips"][0]["start"] == 2.0 and panel.model.tracks[0]["clips"][0]["clip"] == "Anims/Walk.anim"
    assert _form(panel)["Start"].box.value() == 2.0 and _form(panel)["Clip"].value == "Anims/Walk.anim"


def test_tween_end_is_set_with_scene_handles(win, tmp_path):
    """Её 12.12: «у Tween нет гизмо на сцене для позиции, поворота и размера, а для конечной точки требуется объект»."""
    from PyQt6.QtWidgets import QToolButton
    from pg_editor.scene.tools import MoveTool
    win.workspace.make_project(tmp_path)
    holder = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", holder, ["components", "Transform", "Position"], [10.0, 0.0, 0.0])      # родитель сдвинут
    box = presets.create(win.doc, "cube")
    win.doc.edit("x", "scene", {box: {**win.doc.copy("scene", box), "parent": holder}})
    win.doc.select("scene", [box])
    win.files.timeline_requested.emit(str(tmp_path))
    panel, view = win.timeline, win.timeline.view
    panel.add_track("Tween")
    view.resize(900, 200)
    y, x = RULER + ROW / 2, NAMES + 1.0 * view.scale
    QApplication.sendEvent(view, QMouseEvent(QMouseEvent.Type.MouseButtonDblClick, QPointF(x, y), QPointF(x, y), Qt.MouseButton.LeftButton,
                                             Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier))
    button = next(b for b in panel.form_host.widget().findChildren(QToolButton) if b.isCheckable())
    button.setChecked(True)                                           # «Конец — ручками в «Сцене»»
    end = win.viewport.context.bone()
    assert end is not None and end.at().x() == 10.0 and end.at().y() == 1.0      # конец клипа (0,1,0) в мире родителя
    tool = MoveTool(win.viewport.context)
    assert tool.pivot() == end.at()                                    # ручки стоят в конце клипа
    end.begin("Place")
    end.drag("Place", {"shift": [0.0, 0.0, 3.0]})
    clip = panel.model.tracks[0]["clips"][0]
    assert clip["to"]["position"] == [0.0, 1.0, 3.0] and not clip.get("toObject")
    end.begin("Turn")
    end.drag("Turn", {"axis": [0.0, 1.0, 0.0], "angle": 90.0})
    assert clip["turn"] if "turn" in clip else "rotation" in clip["to"]
    assert round(clip["to"]["rotation"][1]) == 90
    end.begin("Size")
    end.drag("Size", {"factor": [2.0, 1.0, 1.0]})
    assert clip["to"]["scale"] == [2.0, 1.0, 1.0]
    panel.undo()
    assert "scale" not in panel.model.tracks[0]["clips"][0]["to"]       # растяжение — одной отменой
    button = next(b for b in panel.form_host.widget().findChildren(QToolButton) if b.isCheckable())
    assert button.isChecked()                                          # форма пересобралась, а ручки всё ещё включены
    button.setChecked(False)
    assert win.viewport.context.bone() is None                         # выключили — ручки снова у объекта

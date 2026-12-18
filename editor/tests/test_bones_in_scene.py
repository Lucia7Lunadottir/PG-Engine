"""Кости в «Сцене» и «Иерархии», как в Unity (её 10.12: «кости всё ещё нельзя анимировать» — она ждала кость в сцене)."""
import shutil

from PyQt6.QtCore import Qt
from PyQt6.QtGui import QVector3D
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from pg_editor.core.anim import anim_clip
from test_animation import blender, pole                         # noqa: F401
from test_engine import built, wait
from test_input import live                                      # noqa: F401
from test_tools import place


def _model(win, tmp_path, pole):                                 # noqa: F811
    (tmp_path / "Models").mkdir(exist_ok=True)
    shutil.copy(pole, tmp_path / "Models/Pole.glb")
    item = place(win, "cube", 0, 0, 0)
    win.doc.patch("x", "scene", item, ["components", "MeshRenderer", "Model"], "Models/Pole.glb")
    win.doc.select("scene", [item])
    win.docks["animation"].raise_()
    wait(lambda: win.bones.skeleton.joints(), 30000)
    return item


@built
@blender
def test_bone_is_chosen_turned_and_keyed(live, tmp_path, pole):      # noqa: F811
    """Щелчок по кости в «Сцене» выбирает её (и в «Иерархии»), гизмо «Вращать» поворачивает — ключ сам встаёт в клип."""
    win = live
    _model(win, tmp_path, pole)
    skeleton, vp = win.bones.skeleton, win.viewport
    bone = skeleton.joints()[0]["name"]
    assert bone in [name["name"] for name in win.hierarchy.bones["names"]]       # ветка «Скелет» под моделью
    vp.use("select")
    at = vp.context.projector().point(QVector3D(*skeleton.find(bone)["at"]))
    QTest.mouseClick(vp, Qt.MouseButton.LeftButton, pos=at.toPoint())
    assert skeleton.bone == bone and win.animation.target == ("Turn", bone)
    assert win.hierarchy.bones["chosen"] == bone                  # и в «Иерархии» выбрана она
    vp.use("rotate")
    tool = vp.tool
    ring = next(all_handle for all_handle in tool.all_handles() if all_handle.name == "z")
    press_point, release_point = ring.lines[len(ring.lines) // 8][0], ring.lines[len(ring.lines) // 3][0]
    tool.press(press_point, False)
    for index in range(1, 6):
        tool.move(press_point + (release_point - press_point) * (index / 5))
    tool.release(release_point)
    wait(lambda: win.animation.own and anim_clip.find(win.animation.own, "Turn", bone), 10000)
    turn = anim_clip.find(win.animation.own, "Turn", bone)["keys"][0][1]
    assert max(abs(angle) for angle in turn) > 5, turn                   # кость повернулась на заметный угол
    assert win.doc.data["scene"][next(iter(win.doc.selection["scene"]))]["components"]["Transform"]["Rotation"] == [0, 0, 0]     # объект стоит
    win.doc.undo.undo()                                          # всё перетаскивание — одна отмена
    assert not anim_clip.find(win.animation.own, "Turn", bone)


@built
@blender
def test_bones_wait_for_the_animation_window(live, tmp_path, pole):      # noqa: F811
    """В обычной работе со сценой кости не мешают: видны и ловят щелчок, только пока открыто окно «Анимация» или выбрана кость."""
    win = live
    _model(win, tmp_path, pole)
    skeleton = win.bones.skeleton
    assert skeleton.shown_for(win.doc.selection["scene"])
    win.docks["animation"].hide()                                # окно «Анимация» закрыли (offscreen вкладки друг друга не прячут)
    QApplication.processEvents()
    assert not skeleton.shown_for(win.doc.selection["scene"])
    win.hierarchy.bone_chosen.emit(skeleton.joints()[0]["name"])      # выбрали в «Иерархии» — видны и так
    assert skeleton.shown_for(win.doc.selection["scene"])
    win.docks["animation"].show()                                # раскладку окон помнят настройки: вернуть как было


@built
@blender
def test_auto_ik_turns_the_parents(live, tmp_path):                  # noqa: F811
    """Её 10.12: «Auto IK как в Blender»: «Двигать» с галочкой тянет кость, а поворачиваются её родители — ключи Turn им."""
    import subprocess
    from test_animation import SCRIPT
    two = SCRIPT.replace("bpy.ops.object.armature_add(); rig = bpy.context.object",
                         "bpy.ops.object.armature_add(); rig = bpy.context.object\nbpy.ops.object.mode_set(mode='EDIT')\n"
                         "tip = rig.data.edit_bones.new('Tip'); tip.head = (0, 0, 1); tip.tail = (0, 0, 2); tip.parent = rig.data.edit_bones[0]\n"
                         "bpy.ops.object.mode_set(mode='OBJECT')")
    path = tmp_path / "Two.glb"
    subprocess.run(["blender", "--background", "--factory-startup", "--python-expr", two % str(path)], check=True, capture_output=True, timeout=60)
    win = live
    _model(win, tmp_path, path)
    skeleton, vp = win.bones.skeleton, win.viewport
    assert "Tip" in skeleton.names()
    skeleton.choose("Tip")
    vp.use("move")
    vp.tool.values["AutoIK"] = True
    tool = vp.tool
    arrow = next(all_handle for all_handle in tool.all_handles() if all_handle.name == "x")
    press_point, release_point = arrow.lines[0][1], arrow.lines[0][1] + (arrow.lines[0][1] - arrow.lines[0][0]) * 2
    tool.press(press_point, False)
    for index in range(1, 6):
        tool.move(press_point + (release_point - press_point) * (index / 5))
    tool.release(release_point)
    root = next(joint["name"] for joint in skeleton.joints() if joint["name"] != "Tip")
    wait(lambda: win.animation.own and anim_clip.find(win.animation.own, "Turn", root), 10000)
    assert not anim_clip.find(win.animation.own, "Place", "Tip")            # сама кость не сдвинута — её довернул родитель
    assert max(abs(angle) for angle in anim_clip.find(win.animation.own, "Turn", root)["keys"][0][1]) > 5


def test_hint_field_picks_an_object_and_sends_its_place(win):
    """Hint у Auto IK (её 10.12): поле объекта у «Двигать», как pole target в Blender; движку уходит, где он в мире."""
    from pg_editor.widgets.reference_fields import EntityEditor
    from test_tools import place
    knee_target = place(win, "cube", 2, 1, -3)
    editors = [widget for widget in win.scene_page.options.findChildren(EntityEditor) if widget.isVisibleTo(win.scene_page.options)]
    assert len(editors) == 1 and editors[0].context is win.inspector           # выбор объекта — как в «Свойствах»
    assert win.bones._hint(knee_target) == {"hint": [2.0, 1.0, -3.0]}
    assert win.bones._hint("") == {} and win.bones._hint("нет такого") == {}

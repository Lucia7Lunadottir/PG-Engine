"""Кости в «Сцене» и «Иерархии», как в Unity (её 10.12: «кости всё ещё нельзя анимировать» — она ждала кость в сцене)."""
import shutil

from PyQt6.QtCore import Qt
from PyQt6.QtGui import QVector3D
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from pg_editor.core import anim_clip as ac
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
    assert bone in win.hierarchy.bones.items                     # ветка «Скелет» под моделью
    vp.use("select")
    at = vp.context.projector().point(QVector3D(*skeleton.find(bone)["at"]))
    QTest.mouseClick(vp, Qt.MouseButton.LeftButton, pos=at.toPoint())
    assert skeleton.bone == bone and win.animation.target == ("Turn", bone)
    assert [i.data(0, Qt.ItemDataRole.UserRole + 2) for i in win.hierarchy.tree.selectedItems() if i.data(0, Qt.ItemDataRole.UserRole + 2)] == [bone]
    vp.use("rotate")
    tool = vp.tool
    ring = next(h for h in tool.all_handles() if h.name == "z")
    a, b = ring.lines[len(ring.lines) // 8][0], ring.lines[len(ring.lines) // 3][0]
    tool.press(a, False)
    for k in range(1, 6):
        tool.move(a + (b - a) * (k / 5))
    tool.release(b)
    wait(lambda: win.animation.own and ac.find(win.animation.own, "Turn", bone), 10000)
    turn = ac.find(win.animation.own, "Turn", bone)["keys"][0][1]
    assert max(abs(v) for v in turn) > 5, turn                   # кость повернулась на заметный угол
    assert win.doc.data["scene"][next(iter(win.doc.selection["scene"]))]["components"]["Transform"]["Rotation"] == [0, 0, 0]     # объект стоит
    win.doc.undo.undo()                                          # всё перетаскивание — одна отмена
    assert not ac.find(win.animation.own, "Turn", bone)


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

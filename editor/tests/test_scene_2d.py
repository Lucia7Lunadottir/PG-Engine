"""Вид «Сцены» 2D: камера редактора без перспективы — в движке и в линзе редактора одинаково."""
import pytest
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QVector3D

from pg_editor.core import picking
from pg_editor.scene.camera import OrbitCamera, Projector
from test_engine import built, real, scene, shoot           # noqa: F401


def _camera_2d():
    camera = OrbitCamera()
    camera.look_from("2d")
    camera.target = QVector3D(0, 0, 0)
    return camera


def test_far_and_near_points_land_on_the_same_pixel():
    projector = Projector(_camera_2d(), 400, 300)
    near, far = projector.point(QVector3D(1, 1, 0)), projector.point(QVector3D(1, 1, -40))
    assert (near - far).manhattanLength() < 1e-3, (near, far)
    perspective = Projector(OrbitCamera(), 400, 300)
    assert (perspective.point(QVector3D(1, 1, 0)) - perspective.point(QVector3D(1, 1, -40))).manhattanLength() > 5


def test_click_in_2d_finds_what_is_under_the_cursor(win):
    from test_tools import place
    win.viewport.look_from("2d")
    win.viewport.camera.target = QVector3D(0, 0, 0)
    cube = place(win, "cube", 3, 2, -20)
    projector = Projector(win.viewport.camera, 400, 300)
    at = projector.point(QVector3D(3, 2, -20))
    hit = picking.nearest(win.doc.data["scene"], projector.origin(at), projector.direction(at))
    assert hit and hit.item_id == cube
    aside = at + QPointF(60, 0)
    miss = picking.nearest(win.doc.data["scene"], projector.origin(aside), projector.direction(aside))
    assert not miss or miss.item_id != cube


def _red_box(image):
    """Ширина и высота красного пятна в пикселях."""
    def red(x, y):
        color = image.pixelColor(x, y)
        return color.red() > 60 and color.red() > 2 * max(color.green(), color.blue())
    xs = [x for x in range(image.width()) for y in range(0, image.height(), 3) if red(x, y)]
    ys = [y for y in range(image.height()) for x in range(0, image.width(), 3) if red(x, y)]
    return (max(xs) - min(xs), max(ys) - min(ys)) if xs else (0, 0)


@built
@pytest.mark.parametrize("depth", [0, -40])
def test_engine_draws_the_2d_view_without_perspective(real, depth):        # noqa: F811
    """Куб 2 м в виде 2D одного размера на любой глубине, и размер совпадает с линзой редактора."""
    real.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", [0, 0, depth], [0] * 3, [2] * 3)))
    camera = _camera_2d()
    image = shoot(real, camera, frames=6)
    width, height = _red_box(image)
    projector = Projector(camera, 400, 300)
    expected = projector.point(QVector3D(1, 0, depth)).x() - projector.point(QVector3D(-1, 0, depth)).x()
    assert abs(width - expected) < 4 and abs(height - expected) < 4, (width, height, expected)


@pytest.mark.parametrize("flat", [True, False])
def test_view_list_shows_2d_when_the_scene_opens_in_2d(win, flat):
    """Её 19.12: «обычный вид показывается, хотя активен 2D». Сцена с плоской камерой открывается в 2D — список видов
    над «Сценой» показывает «2D»; обычная сцена — «Обычный вид». Выбор из списка и обратно тоже виден."""
    from PyQt6.QtWidgets import QComboBox
    from pg_editor.core import presets
    win.doc.reset(presets.starter(win.doc, "2d" if flat else "3d"))
    win.workspace._first_view()
    views = next(box for box in win.scene_page.findChildren(QComboBox) if box.findData("2d") >= 0)
    assert views.currentData() == ("2d" if flat else "perspective")
    win.viewport.look_from("perspective" if flat else "2d")
    assert views.currentData() == ("perspective" if flat else "2d")

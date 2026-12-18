"""Кнопки, которые прячут и показывают всё, что нарисовано поверх сцены."""
import pytest
from PyQt6.QtCore import QPoint, Qt
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QToolButton

from pg_editor.core import schema, transforms
from pg_editor.scene.gizmo_buttons import StayingMenu
from pg_editor.scene.gizmo_options import KINDS, GizmoOptions
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, scene, view, wait, real  # noqa: F401
from test_tools import place


@pytest.fixture
def options(win):
    result = win.viewport.gizmos
    yield result
    for name in result.values:              # настройки общие для всех тестов файла
        result.set(name, True)


def picture(win):
    return win.viewport.grab().toImage().copy()


@pytest.mark.parametrize("kind, component", [(key, component) for key, all_ in KINDS.items() for component in sorted(all_)])
def test_each_switch_hides_its_icons(win, options, kind, component):
    item = place(win, "cube", 1, 1, 1)
    components = win.doc.data["scene"][item]["components"]
    win.doc.edit("x", "scene", {item: {**win.doc.data["scene"][item], "components": {"Transform": components["Transform"], component: schema.fill({}, schema.COMPONENTS[component])}}})
    if component in ("CameraPath", "TerrainSpline"):        # рельсы и сплайны земли рисуются по точкам-детям
        for x in (0, 2):
            place(win, "cube", x, 1, 0, parent=item)
    win.doc.select("scene", [])
    shown = picture(win)
    for other in KINDS:
        if other != kind:
            options.set(other, False)
    alone = picture(win)
    options.set(kind, False)
    nothing = picture(win)
    assert alone != nothing                 # галочка прячет свой значок
    options.set_kinds(True)
    assert picture(win) == shown            # и всё возвращается как было
    options.set("all", False)
    assert picture(win) == nothing


@pytest.mark.parametrize("name", ["grid", "handles", "names", "axes", "hints"])
def test_parts_of_the_window_hide(win, options, name):
    win.doc.select("scene", [place(win, "cube", 0, .5, 0)])
    win.scene_page.use("move")
    shown = picture(win)
    options.set(name, False)
    assert picture(win) != shown
    options.set(name, True)
    assert picture(win) == shown


def test_master_hides_everything_but_grid(options):
    options.set("all", False)
    assert options.shows("grid") and not any(options.shows(kind) for kind in KINDS)
    options.set("all", True)
    assert all(options.shows(kind) for kind in KINDS)


def test_hidden_icon_and_handles_do_not_catch_the_mouse(win, options):
    lamp = place(win, "light", 2, 2, 0)
    ctx = win.viewport.context
    at = ctx.projector().point(transforms.origin(win.doc.data["scene"], lamp))
    assert ctx.pick(at) == lamp
    options.set("lights", False)
    assert ctx.pick(at) != lamp
    win.scene_page.use("move")
    win.doc.select("scene", [lamp])
    tool = win.viewport.tool
    grip = tool.all_handles()[0].lines[0][1]
    assert tool.handle_at(grip)
    options.set("handles", False)
    assert tool.handle_at(grip) is None


def test_key_and_menu(win, options):
    win.viewport.setFocus()
    QTest.keyClick(win.viewport, Qt.Key.Key_G)
    assert not options.values["all"]
    QTest.keyClick(win.viewport, Qt.Key.Key_G)
    assert options.values["all"]
    menu = next(widget.menu() for widget in win.scene_page.findChildren(QToolButton) if isinstance(widget.menu(), StayingMenu))
    actions = [action for action in menu.actions() if action.isCheckable()]
    assert len(actions) == len(KINDS)
    menu.popup(QPoint(0, 0))
    QTest.mouseClick(menu, Qt.MouseButton.LeftButton, pos=menu.actionGeometry(actions[0]).center())
    assert menu.isVisible() and not options.values["lights"]        # список не закрылся
    menu.actions()[1].trigger()
    assert not any(action.isChecked() for action in actions)
    options.set("all", False)
    menu.actions()[0].trigger()
    assert options.values["all"] and all(action.isChecked() for action in actions)
    menu.close()


def test_choice_is_remembered(options):
    options.set("cameras", False)
    assert not GizmoOptions().values["cameras"]


def test_game_window_has_its_own_button(win):
    shown, view_ = [], win.game_view
    from pg_editor.scene import camera_guides
    old, camera_guides.paint = camera_guides.paint, lambda *arguments: shown.append(1)
    try:
        view_.image, view_.camera_shown = picture(win), lambda: {"x": 1}
        view_.grab()
        assert shown
        view_.gizmos.setChecked(False)
        shown.clear()
        view_.grab()
        assert not shown
    finally:
        view_.gizmos.setChecked(True)
        camera_guides.paint = old


def count_colors(engine, camera, match, **extra):
    """Сколько точек подходящего цвета на кадре движка."""
    for _ in range(4):
        count = len(engine.frames)
        engine.request(**{**view(camera), "outline": False, "colliders": False, **extra})
        wait(lambda: len(engine.frames) > count)
    image = engine.frames[-1]
    colors = (image.pixelColor(x, y) for x in range(image.width()) for y in range(image.height()))
    return sum(match(color) for color in colors)


def yellow(color):
    return color.red() > 150 and color.green() > 90 and color.blue() < 90


def green(color):
    return color.green() > 120 and color.green() > 1.6 * max(color.red(), color.blue())


def cube_scene(engine):
    engine.doc.reset(scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", [0, 1, 0], [0] * 3, [1] * 3)))
    engine.doc.select("scene", ["1"])
    return OrbitCamera()


@built
def test_engine_hides_the_outline(real):                # noqa: F811
    camera = cube_scene(real)
    assert [count_colors(real, camera, yellow, outline=on) > 50 for on in (True, False, True)] == [True, False, True]


@built
def test_collider_contour(real):                        # noqa: F811
    camera = cube_scene(real)

    def lines():
        return count_colors(real, camera, green, colliders=True)
    assert lines() > 50 and count_colors(real, camera, green) == 0
    small = ["components", "Collider", "Size"]
    real.doc.patch("x", "scene", "1", small, [.4, .4, .4])
    assert lines() > 20                                 # внутри куба, а всё равно видно
    for shape in ("Sphere", "Capsule", "Cylinder", "Mesh"):
        real.doc.patch("x", "scene", "1", ["components", "Collider", "Shape"], shape)
        assert lines() > 20, shape
    real.doc.select("scene", [])
    assert lines() == 0                                 # только у выделенных
    real.doc.select("scene", ["1"])
    item = real.doc.copy("scene", "1")
    del item["components"]["Collider"]
    real.doc.edit("x", "scene", {"1": item})
    assert lines() == 0


def gizmo_frame(engine, camera, frames=8, **extra):
    for _ in range(frames):
        count = len(engine.frames)
        engine.request(**{**view(camera), **extra})
        wait(lambda: len(engine.frames) > count)
    return engine.frames[-1]


@built
def test_gizmos_are_not_reflected(real):                # noqa: F811
    """Выделенный куб — за спиной камеры: в зеркале виден он сам, но не его рамка и не контур."""
    from test_mirrors import reds, stage
    camera = stage(real)
    real.doc.select("scene", ["c"])
    real.doc.patch("x", "scene", "c", ["components", "Collider", "Shape"], "Sphere")

    def green_and_yellow(**extra):
        camera.yaw += .5                                # неподвижное зеркало не перерисовывается: шевелим камеру
        image = gizmo_frame(real, camera, **extra)
        assert reds(image)
        return sum(green(color) or yellow(color) for x in range(400) for y in range(300) if (color := image.pixelColor(x, y)))
    plain = green_and_yellow(outline=False, colliders=False)
    assert abs(green_and_yellow(outline=True, colliders=True) - plain) < 5


@built
@pytest.mark.parametrize("msaa", ["Off", "X2", "X4", "X8"])
def test_gizmos_with_any_antialiasing(real, msaa):      # noqa: F811
    camera = cube_scene(real)
    real.send(type="settings", settings={"Antialiasing": msaa})
    assert count_colors(real, camera, yellow, outline=True) > 50
    wall = scene(("sky", [0] * 3, [0] * 3, [1] * 3), ("cube", [0, 1, 0], [0] * 3, [1] * 3), ("cube", [0, 1, 0], [0] * 3, [3, 3, 3]))
    real.doc.reset(wall)
    real.doc.select("scene", ["1"])
    assert count_colors(real, camera, yellow, outline=True) == 0        # рамка внутри большого куба: не видно


@built
def test_grid_in_an_empty_scene(real):                  # noqa: F811
    real.doc.reset({"scene": {}})
    assert gizmo_frame(real, OrbitCamera(), grid=True) != gizmo_frame(real, OrbitCamera(), grid=False)


def test_light_probes_show_their_box_and_points_when_selected(win, options):
    """Её слова 10.12: «Light Probes без гизмо». Коробка видна всегда, точки сетки — у выделенного."""
    def yellow(image):
        return sum(1 for x in range(0, image.width(), 2) for y in range(0, image.height(), 2)
                   if (color := image.pixelColor(x, y)).red() > 200 and color.green() > 160 and color.blue() < 120)
    item = place(win, "cube", 0, 1, 0)
    components = win.doc.data["scene"][item]["components"]
    probes = {**schema.fill({}, schema.COMPONENTS["LightProbes"]), "Size": [6, 3, 6], "Step": 1}
    win.doc.edit("x", "scene", {item: {**win.doc.data["scene"][item], "components": {"Transform": components["Transform"], "LightProbes": probes}}})
    win.doc.select("scene", [])
    alone = yellow(picture(win))
    options.set("zones", False)
    assert yellow(picture(win)) < alone                          # коробка — это гизмо зон
    options.set("zones", True)
    win.doc.select("scene", [item])
    assert yellow(picture(win)) > alone * 1.3                    # у выделенного — ещё и точки

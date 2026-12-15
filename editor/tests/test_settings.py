"""Окно «Настройки»."""
import json

import pytest

from pg_editor.core import presets, project_settings, schema
from pg_editor.panels.settings.pages import GROUPS
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot                       # noqa: F401
from test_play import errors, game, pause, play                  # noqa: F401
from test_prefabs import project                                 # noqa: F401


@pytest.fixture
def opened(project):                                             # noqa: F811
    return project, project.settings_window.open()


def found(window):
    from pg_editor.panels.settings.window import PAGE
    return [i.data(0, PAGE).name for i in window.items() if not i.isHidden()]


@pytest.mark.parametrize("text,page", [("SSR", "PostProcessing"), ("ssr", "Quality"), ("lumen", "LightProbes"), ("туман", "VolumetricFog"), ("геймпад", "input"), ("bloom", "PostProcessing"), ("fps", "profiler")])
def test_search_finds_the_page(opened, text, page):
    window = opened[1]
    window.search.setText(text)
    assert page in found(window) and window.page.name in found(window)
    window.search.setText("")
    assert len(found(window)) == sum(map(len, GROUPS.values()))


def test_search_shows_only_the_wanted_fields(opened):
    win, window = opened
    presets.create(win.doc, "post")
    window.search.setText("reflections")
    window.show_page(next(p for p in GROUPS["settings.group_scene"] if p.name == "PostProcessing"))
    assert list(window.editors) == ["Reflections"]


def test_scene_page_adds_and_edits_with_undo(opened):
    win, window = opened
    page = next(p for p in GROUPS["settings.group_scene"] if p.name == "PostProcessing")
    for i in [i for i, e in win.doc.data["scene"].items() if page.name in e["components"]]:
        win.doc.delete("x", "scene", [i])
    window.show_page(page)
    assert not window.editors
    window._add()
    assert "Reflections" in window.editors
    window.editors["Reflections"].edited.emit("Full")
    assert win.doc.data["scene"][window.item_id]["components"]["PostProcessing"]["Reflections"] == "Full"
    win.doc.undo.undo()
    win.doc.undo.undo()
    assert not window.editors                                    # объекта снова нет — страница предлагает добавить


def test_every_page_opens(opened):
    for pages in GROUPS.values():
        for page in pages:
            opened[1].show_page(page)


@pytest.mark.parametrize("name", ["input", "layers", "shader", "animator", "profiler"])
def test_links_lead_somewhere(opened, name, monkeypatch):
    win, window = opened
    seen = []
    monkeypatch.setattr(win, "show_layers", lambda: seen.append("layers"))
    before = win.tabs.currentWidget()
    window.link.emit(name)
    assert seen or win.tabs.currentWidget() is not before or name == "profiler"


def test_input_and_layers_are_shown_on_their_pages(opened):
    """Её 10.12: страницы в «Настройках» не должны прятать окно за кнопкой «Открыть»."""
    from PyQt6.QtWidgets import QPushButton
    from pg_editor.app.input_link import InputPlace
    from pg_editor.app.window_place import WindowPlace
    win, window = opened
    for name in ("input", "layers"):                             # оба окна — на C#: на странице стоит место под их вид
        window.choose(name)
        inside = window.body.widget()
        assert inside.findChildren(WindowPlace) and not [b for b in inside.findChildren(QPushButton) if b.text() == "Открыть"]
    assert sorted(win.extensions.windows.embedded.names.values()) == ["input", "layers"]
    window.choose("input")
    place = window.body.widget().findChildren(InputPlace)[0]
    assert place in win.input.places and place is not win.input.host      # страница — ещё одно место того же окна «Управление»
    assert win.extensions.windows.embedded.names                       # и ещё один его вид на C#
    win.input.add()                                              # правка — та же, что во вкладке: документ один
    assert win.input.current in win.doc.data["input"]
    window.choose("Input")
    window.editors["PressPoint"].edited.emit(.7)
    assert project_settings.load(win.workspace.project)["Input"]["PressPoint"] == .7


def test_project_settings_are_saved(opened):
    win, window = opened
    window.choose("Quality")
    window.editors["Grass"].edited.emit(.5)
    assert project_settings.load(win.workspace.project)["Quality"]["Grass"] == .5


@pytest.mark.parametrize("raw", ["", "[]", "{", json.dumps({"Quality": 5}), json.dumps({"Quality": {"Shadows": "?", "Detail": 900, "Grass": "x"}})])
def test_broken_file_means_usual_settings(tmp_path, raw):
    (tmp_path / project_settings.FILE).write_text(raw)
    now = project_settings.load(tmp_path)["Quality"]
    assert now["Shadows"] == "High" and now["Detail"] <= 4 and now["Grass"] == 1 and set(now) == {f.name for f in schema.SETTINGS["Quality"]}


@built
def test_quality_reaches_the_picture(real, tmp_path):            # noqa: F811
    cube, floor, sun, sky = (presets.make(real.doc, p) for p in ("cube", "plane", "light", "sky"))
    cube["components"]["Transform"].update(Position=[0, 1.5, 0], Scale=[2, 2, 2])
    sun["components"]["Transform"]["Rotation"] = [-89, 0, 0]
    real.project = str(tmp_path)
    real.doc.reset({"scene": {"c": cube, "f": floor, "l": sun, "s": sky}})

    def picture(camera=None, **quality):
        real.send(type="settings", settings={"Quality": {f.name: f.default for f in schema.SETTINGS["Quality"]} | quality})
        return shoot(real, camera or OrbitCamera(), 4)

    def dark(image):
        floor_light = image.pixelColor(120, 190).lightness()
        return sum(image.pixelColor(x, y).lightness() < floor_light * .7 for x in range(160, 240, 2) for y in range(165, 200, 2))
    assert dark(picture()) > dark(picture(Shadows="Off")) + 10
    cube["components"]["Transform"].update(Position=[0, 9, 0], Scale=[12, 12, 12])
    floor["components"]["Transform"]["Scale"] = [20, 1, 20]
    real.doc.reset({"scene": {"c": cube, "f": floor, "l": sun, "s": sky}})
    camera = OrbitCamera()
    camera.distance = 60                        # 12.12: ShadowDistance — дальше него солнце теней не бросает
    near, far = dark(picture(camera, ShadowDistance=10)), dark(picture(camera, ShadowDistance=150))
    assert far > near + 10, (near, far)


@built
@pytest.mark.parametrize("level", ["Off", "X2", "X4", "X8"])
def test_antialiasing_is_taken_at_the_start(real, tmp_path, level):      # noqa: F811
    """Сглаживание Stride берёт один раз, при запуске: поэтому оно приходит вместе с первой сценой."""
    project_settings.save(tmp_path, {"Quality": {"Antialiasing": level}})
    cube, sky = presets.make(real.doc, "cube"), presets.make(real.doc, "sky")
    cube["components"]["Transform"].update(Position=[0, 1, 0], Rotation=[10, 20, 30], Scale=[3, 3, 3])
    cube["components"]["MeshRenderer"]["Color"] = "#ff0000"
    real.project = str(tmp_path)
    real.doc.reset({"scene": {"c": cube, "s": sky}})
    image = shoot(real, OrbitCamera(), 4)
    edges = sum(20 < image.pixelColor(x, y).green() < 110 and image.pixelColor(x, y).red() > 60 for x in range(400) for y in range(300))
    EDGES[level] = edges                                         # у края куба: со сглаживанием полутонов больше
    if level != "Off":
        assert edges > EDGES["Off"] + 15, EDGES


EDGES = {}


@built
@pytest.mark.parametrize("mode", ["Quality", "Performance"])
def test_upscaled_game_looks_the_same(game, tmp_path, mode):     # noqa: F811
    """FSR: размер кадра прежний, и картинка почти та же."""
    def picture():
        play(game)
        pause(400)
        image = game.game_view.image.copy()
        game.play.stop()
        assert not errors(game), errors(game)
        return image
    usual = picture()
    project_settings.save(tmp_path, {"Quality": {"Upscaling": mode}})
    upscaled = picture()
    assert usual.size() == upscaled.size()
    spots = [(x, y) for x in range(0, usual.width(), 5) for y in range(0, usual.height(), 5)]
    far = [abs(usual.pixelColor(*s).lightness() - upscaled.pixelColor(*s).lightness()) for s in spots]
    assert sum(far) / len(far) < 3 and any(far), sum(far) / len(far)

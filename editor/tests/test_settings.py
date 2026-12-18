"""Окно «Настройки» — на C# (engine/src/PG.Editor/Settings). Здесь — что редактор ему отдаёт и что делает по его просьбе;
само окно в редакторе — test_settings_window.py; поиск и страница — SettingsTests на C#."""
import json

import pytest

from helpers import run
from pg_editor.app.remote_base import RemoteError
from pg_editor.core import presets, project_settings, schema
from pg_editor.core import settings_pages
from pg_editor.core.settings_pages import GROUPS
from pg_editor.kit import tr
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot                       # noqa: F401
from test_play import errors, game, pause, play                  # noqa: F401
from test_prefabs import project                                 # noqa: F401


@pytest.fixture
def opened(project):                                             # noqa: F811
    return project, project.settings_window.open()


def shown(win):
    """Открытая страница, как её получает окно."""
    return win.settings_window.link.state()["shown"]


@pytest.mark.parametrize("text,page", [("SSR", "PostProcessing"), ("ssr", "Quality"), ("lumen", "LightProbes"), ("туман", "VolumetricFog"), ("геймпад", "input"), ("bloom", "PostProcessing"), ("fps", "profiler")])
def test_search_finds_the_page(opened, text, page):
    """Окно ищет по словам, которые редактор дал каждой странице: название, поля, подсказки вроде «SSR»."""
    win, link = opened
    listed = {page["name"]: page["words"] for group in link.state()["groups"] for page in group["pages"]}
    assert text.casefold() in listed[page] and len(listed) == sum(map(len, GROUPS.values()))
    assert all(words == words.casefold() for words in listed.values())
    assert text.casefold() in settings_pages.words(settings_pages.find(page), tr)


def test_scene_page_adds_and_edits_with_undo(opened):
    win, link = opened
    for item_id in [entity_id for entity_id, entity in win.doc.data["scene"].items() if "PostProcessing" in entity["components"]]:
        win.doc.delete("x", "scene", [item_id])
    run(win, "settings_choose", name="PostProcessing")
    assert shown(win)["kind"] == "scene" and shown(win)["target"] == ""       # в сцене его нет: страница предлагает добавить
    assert run(win, "settings_add") and not run(win, "settings_add")
    target = shown(win)["target"]
    assert target and "Reflections" in [field["name"] for field in shown(win)["fields"]]
    run(win, "set", id=target, component="PostProcessing", field="Reflections", value="Full")      # так пишет поле окна — как в «Свойствах»
    assert win.doc.data["scene"][target]["components"]["PostProcessing"]["Reflections"] == "Full"
    win.doc.undo.undo()
    win.doc.undo.undo()
    assert shown(win)["target"] == ""                            # объекта снова нет


def test_every_page_opens(opened):
    win, link = opened
    for group in GROUPS.values():
        for page in group:
            run(win, "settings_choose", name=page.name)
            now = shown(win)
            assert (now["name"], now["kind"]) == (page.name, page.kind) and now["title"] and not now["title"].startswith("settings.")
            assert bool(now["fields"]) == (page.kind in (settings_pages.PROJECT, settings_pages.SCENE))
    with pytest.raises(RemoteError):
        run(win, "settings_choose", name="нет такой")


@pytest.mark.parametrize("name", ["input", "layers", "shader", "animator", "profiler"])
def test_links_lead_somewhere(opened, name, monkeypatch):
    win, link = opened
    seen = []
    monkeypatch.setattr(win, "show_layers", lambda: seen.append("layers"))
    before = win.tabs.currentWidget()
    run(win, "settings_go", name=name)
    assert seen or win.tabs.currentWidget() is not before or name == "profiler"


def test_input_and_layers_are_shown_on_their_pages(opened):
    """Её 10.12: страницы в «Настройках» не должны прятать окно за кнопкой «Открыть»: на них стоит второй вид окна."""
    from pg_editor.app.input_link import InputPlace
    from pg_editor.app.window_place import WindowPlace
    win, link = opened
    views = win.extensions.windows.embedded
    for name in ("input", "layers"):
        run(win, "settings_choose", name=name)
        assert shown(win)["kind"] == "embed"
    place = views.page("input")                                  # так страница окна ставит «Управление» внутрь
    assert isinstance(place, InputPlace) and place in win.input.places and place is not win.input.host
    assert isinstance(views.page("layers"), WindowPlace) and sorted(views.names.values()) == ["input", "layers"]
    win.input.add()                                              # правка — та же, что во вкладке: документ один
    assert win.input.current in win.doc.data["input"]
    run(win, "settings_choose", name="Input")
    run(win, "settings_set", name="PressPoint", value=.7)
    assert project_settings.load(win.workspace.project)["Input"]["PressPoint"] == .7


def test_project_settings_are_saved(opened):
    win, link = opened
    run(win, "settings_choose", name="Quality")
    count = win.doc.undo.count()
    run(win, "settings_set", name="Grass", value=.5)
    assert project_settings.load(win.workspace.project)["Quality"]["Grass"] == .5 and shown(win)["values"]["Grass"] == .5
    assert win.doc.undo.count() == count                         # это файл проекта, а не правка сцены
    with pytest.raises(RemoteError):
        run(win, "settings_set", name="Нет", value=1)


@pytest.mark.parametrize("raw", ["", "[]", "{", json.dumps({"Quality": 5}), json.dumps({"Quality": {"Shadows": "?", "Detail": 900, "Grass": "x"}})])
def test_broken_file_means_usual_settings(tmp_path, raw):
    (tmp_path / project_settings.FILE).write_text(raw)
    now = project_settings.load(tmp_path)["Quality"]
    assert now["Shadows"] == "High" and now["Detail"] <= 4 and now["Grass"] == 1 and set(now) == {field.name for field in schema.SETTINGS["Quality"]}


@built
def test_quality_reaches_the_picture(real, tmp_path):            # noqa: F811
    cube, floor, sun, sky = (presets.make(real.doc, preset) for preset in ("cube", "plane", "light", "sky"))
    cube["components"]["Transform"].update(Position=[0, 1.5, 0], Scale=[2, 2, 2])
    sun["components"]["Transform"]["Rotation"] = [-89, 0, 0]
    real.project = str(tmp_path)
    real.doc.reset({"scene": {"c": cube, "f": floor, "l": sun, "s": sky}})

    def picture(camera=None, **quality):
        real.send(type="settings", settings={"Quality": {field.name: field.default for field in schema.SETTINGS["Quality"]} | quality})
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
    far = [abs(usual.pixelColor(*spot).lightness() - upscaled.pixelColor(*spot).lightness()) for spot in spots]
    assert sum(far) / len(far) < 3 and any(far), sum(far) / len(far)

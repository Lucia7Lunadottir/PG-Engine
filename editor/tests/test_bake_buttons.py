"""Кнопки компонентов ([InspectorButton] у поля struct компонента): «Запечь навигацию» у NavMesh, «Запечь свет» у LightProbes."""
from PyQt6.QtWidgets import QPushButton

from pg_editor.core import presets
from pg_editor.kit import tr
from pg_editor.app.baking import NavBakeActions
from test_baking import Space
from test_engine import built, real, wait                        # noqa: F401
from test_play import game, pause                                # noqa: F401


def button(win, words):
    found = [b for b in win.inspector.findChildren(QPushButton) if b.text() == str(tr(words)) and b.isVisibleTo(win.inspector)]
    assert found, [b.text() for b in win.inspector.findChildren(QPushButton)]
    return found[0]


@built
def test_baking_navigation_writes_a_map_the_component_remembers(real, tmp_path):        # noqa: F811
    floor, nav = presets.make(real.doc, "plane"), presets.make(real.doc, "nav_mesh")
    floor["components"]["Transform"]["Scale"] = [4, 1, 4]
    floor["components"].setdefault("Collider", {})
    real.project = str(tmp_path)
    real.doc.reset({"scene": {"f": floor, "n": nav}}, str(tmp_path / "Main.pgscene"))
    status = []
    NavBakeActions(real.doc, Space(tmp_path), real, status.append).bake("n")
    wait(lambda: real.doc.data["scene"]["n"]["components"]["NavMesh"]["Baked"], 30000)
    assert (tmp_path / "Navigation/Main.pgnav").stat().st_size > 100 and status[-1] == ""
    assert real.doc.data["scene"]["n"]["components"]["NavMesh"]["Baked"] == "Navigation/Main.pgnav"


def test_the_navmesh_button_asks_to_bake_this_object(game):        # noqa: F811
    win = game
    win.extensions.windows.widgets = False
    nav = presets.create(win.doc, "nav_mesh")
    win.doc.select("scene", [nav])
    pause(300)
    asked = []
    win.nav_baking.bake = asked.append
    button(win, "button.bake_nav").click()
    assert asked == [nav]


def test_the_light_button_shows_only_for_baked_light(game):                 # noqa: F811
    win = game
    win.extensions.windows.widgets = False
    probes = presets.create(win.doc, "light_probes")
    win.doc.select("scene", [probes])
    pause(300)
    asked = []
    win.baking.bake = asked.append
    button(win, "button.bake_light").click()
    assert asked == [probes]
    win.doc.patch("x", "scene", probes, ["components", "LightProbes", "Mode"], "Realtime")
    pause(300)
    assert not [b for b in win.inspector.findChildren(QPushButton) if b.text() == str(tr("button.bake_light")) and b.isVisibleTo(win.inspector)]


def test_the_rig_card_opens_the_model_rig(game, monkeypatch):        # noqa: F811
    """Её слова 10.12: «компонент Rig полностью пустой». Теперь в нём кнопка к цепочкам костей модели (своей или у детей)."""
    win = game
    win.extensions.windows.widgets = False
    pony, body = presets.create(win.doc, "empty"), presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", body, ["parent"], pony)
    win.doc.patch("x", "scene", body, ["components", "MeshRenderer", "Model"], "Models/Pony.glb")
    win.doc.patch("x", "scene", pony, ["components", "Rig"], {})
    opened = []
    monkeypatch.setattr(win.assets, "open_settings", opened.append)
    win.doc.select("scene", [pony])
    pause(300)
    button(win, "button.rig_setup").click()
    assert [p.name for p in opened] == ["Pony.glb"]


def test_a_rig_without_a_model_says_so_in_the_console(game):        # noqa: F811
    win = game
    win.extensions.windows.widgets = False
    pony = presets.create(win.doc, "empty")
    win.doc.patch("x", "scene", pony, ["components", "Rig"], {})
    win.doc.select("scene", [pony])
    pause(300)
    button(win, "button.rig_setup").click()
    assert any(str(tr("rig.no_model")) in text for _level, text in win.lines)

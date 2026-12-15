"""Риг сам: движок угадывает тип скелета и цепочки костей и рассказывает редактору — их видно в карточке Rig (её слова 10.12: «автоматизации нет»)."""
import shutil


from pg_editor.core import presets
from pg_editor.core.anim import rigs
from pg_editor.kit import tr
from pg_editor.app.rig_summary import summary
from test_assets import blender
from test_engine import built, real, shoot, wait                 # noqa: F401
from test_play import game, pause                                # noqa: F401
from test_retarget import models                                 # noqa: F401
from pg_editor.scene.camera import OrbitCamera


@blender
@built
def test_the_engine_tells_what_it_found_in_a_skeleton(real, tmp_path, models):        # noqa: F811
    (tmp_path / "Models").mkdir()
    shutil.copy(models / "Pony.glb", tmp_path / "Models/Pony.glb")
    real.model.connect(lambda message: rigs.learn(message["name"], message.get("rig")))
    pony = presets.make(real.doc, "cube")
    pony["components"]["MeshRenderer"]["Model"] = "Models/Pony.glb"
    real.project = str(tmp_path)
    real.open_project(str(tmp_path))
    real.doc.reset({"scene": {"p": pony}}, str(tmp_path / "Main.pgscene"))
    shoot(real, OrbitCamera(), 3)
    wait(lambda: rigs.of("Models/Pony.glb") is not None, 20000)
    rig = rigs.of("Models/Pony.glb")
    assert rig["chains"]["LeftLeg"] == ["LB Hip", "LB Upper Hoof", "LB Lower Hoof"] and rig["chains"]["Spine"] == ["Spine"]
    lines = summary(rig, "Pony")
    assert "✓ LeftLeg — LB Hip, LB Upper Hoof, LB Lower Hoof" in lines and "✗ Tail — " + str(tr("rig.missing")) in lines


@built
def test_the_rig_card_shows_the_skeleton(game):                  # noqa: F811
    win = game
    pony = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", pony, ["components", "MeshRenderer", "Model"], "Models/Pony.glb")
    win.doc.patch("x", "scene", pony, ["components", "Rig"], {})
    rigs.learn("Models/Pony.glb", {"kind": "Pony", "chains": {"Spine": ["Spine", "Chest"], "LeftArm": ["LF Upper Hoof"]}})
    win.doc.select("scene", [pony])
    wait(lambda: "builtin:inspector" in win.extensions.windows.views, 30000)
    view = win.extensions.windows.views["builtin:inspector"]
    text = lambda: "\n".join(view.texts())                      # noqa: E731
    wait(lambda: "✓ Spine — Spine, Chest" in text(), 20000)
    assert str(tr("rig.kind_auto", tr("rig.Pony"), tr("rig.Pony"))) in text() and "✗ Tail" in text()

"""WheelCollider: машина из сцены едет от мотора, заданного в «Свойствах». Подробности — engine/tests/PG.Physics.Tests/WheelTests.cs."""
import pytest

from test_engine import built                                    # noqa: F401
from test_play import errors, game, play, wait                   # noqa: F401
from test_tools import place


@built
@pytest.mark.parametrize("motor", [400, 0])
def test_car_from_scene_drives_on_its_wheels(game, tmp_path, motor):    # noqa: F811
    win, doc = game, game.doc
    for pony_id in [entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] == "Pony"]:
        doc.edit("x", "scene", {pony_id: None})
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/TellCar.cs").write_text("""public partial struct TellCar : IComponent { int n; void Update(in Transform t) {
        if (++n == 60) Console.WriteLine(FormattableString.Invariant($"CAR {t.Position.Y:0.00} {t.Position.Z:0.00}")); } }""")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    car = place(win, "cube", 0, 1.2, 1)
    doc.patch("x", "scene", car, ["components", "Transform", "Scale"], [2.0, .6, 4.0])
    doc.select("scene", [car])
    win.inspector.add_component("RigidBody")
    win.inspector.add_component("TellCar")
    doc.patch("x", "scene", car, ["components", "RigidBody", "Mass"], 1000.0)
    for x, z in ((-.45, -.35), (.45, -.35), (-.45, .35), (.45, .35)):
        wheel = place(win, "empty", x, -.5, z, parent=car)
        doc.select("scene", [wheel])
        win.inspector.add_component("WheelCollider")
        doc.patch("x", "scene", wheel, ["components", "WheelCollider", "MotorTorque"], float(motor))
    play(win)
    wait(lambda: any("CAR" in text for _level, text in win.lines), 25000)
    _word, height, forward = next(text for _level, text in win.lines if "CAR" in text).split()[:3]
    assert not errors(win), errors(win)
    assert float(height) > .7, height                            # стоит на колёсах, а не лежит брюхом (0,3)
    assert (float(forward) < 0) if motor else abs(float(forward) - 1) < .2, forward      # стояла на z = 1

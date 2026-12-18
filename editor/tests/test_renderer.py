"""Материалы из кода игры: Renderer.Set и Renderer.SetMaterial (engine/src/PG.Game/Look/Renderer.cs)."""
import json

from PyQt6.QtGui import QColor

from pg_editor.core import presets, schema
from test_engine import built, wait                              # noqa: F401
from test_play import errors, game, play                         # noqa: F401

CODE = """
public partial struct Paint : IComponent
{
    public ObjectLink Left, Right;
    public Color Tint = Color.red;
    int n;

    void Update(ref Transform transform)
    {
        n++;
        transform.Rotation = Quaternion.Euler(0, n, 0) * Quaternion.identity;      // повороты компилируются в коде игры
        transform.Position += Vector3.up.normalized * 0;
        if (n <= 40) Left.MeshRenderer.Material.Color = Color.Lerp(Color.black, Tint, Mathf.Clamp01(n / 40f));
        if (n == 140) { Renderer.Set(Left, "Emission", new Vector3(1, 0, 0)); Renderer.Set(Left, "EmissionPower", 2); Renderer.SetMaterial(Right, new MaterialAssetLink("Blue.pgmat")); }
        if (n == 20 || n == 120 || n == 240) Console.WriteLine("AT " + n);
    }
}
"""


def colors(win):
    """Сколько красных и синих точек слева и справа."""
    image = win.game_view.image
    found = {"left red": 0, "right red": 0, "left blue": 0, "right blue": 0}
    for x in range(0, image.width(), 4):
        for y in range(0, image.height(), 4):
            color = QColor(image.pixel(x, y))
            side = "left" if x < image.width() / 2 else "right"
            if color.red() > 80 and color.red() > 2 * max(color.green(), color.blue()):
                found[f"{side} red"] += 1
            if color.blue() > 80 and color.blue() > 2 * max(color.green(), color.red()):
                found[f"{side} blue"] += 1
    return found


@built
def test_code_paints_one_object_not_its_material(game, tmp_path):     # noqa: F811
    win, doc = game, game.doc
    for pony_id in [entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] == "Pony"]:
        doc.edit("x", "scene", {pony_id: None})
    (tmp_path / "Gray.pgmat").write_text(json.dumps({"Color": "#808080"}))
    (tmp_path / "Blue.pgmat").write_text(json.dumps({"Color": "#2040ff"}))
    camera = next(entity_id for entity_id, entity in doc.data["scene"].items() if "Camera" in entity["components"])
    doc.patch("x", "scene", camera, ["components", "Transform"], {"Position": [0, 1.5, 6], "Rotation": [0, 0, 0], "Scale": [1, 1, 1]})
    sides = []
    for x in (-1.3, 1.3):
        cube = presets.create(doc, "cube")
        doc.patch("x", "scene", cube, ["components", "Transform"], {"Position": [x, 1.5, 0], "Rotation": [0, 0, 0], "Scale": [2, 2, 2]})
        doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "Gray.pgmat")
        sides.append(cube)
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Paint.cs").write_text(CODE)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    presets.create(doc, "empty")
    win.inspector.add_component("Paint")
    holder = doc.selection["scene"][0]
    doc.patch("x", "scene", holder, ["components", "Paint", "Left"], sides[0])
    doc.patch("x", "scene", holder, ["components", "Paint", "Right"], sides[1])
    tint = schema.COMPONENTS["Paint"]
    assert next(field for field in tint if field.name == "Tint").kind == "color"          # поле Color — выбор цвета в «Свойствах»
    play(win)
    wait(lambda: any(text == "AT 20" for _l, text in win.lines), 20000)
    before = colors(win)
    assert before["right red"] == 0, before
    wait(lambda: any(text == "AT 120" for _l, text in win.lines), 20000)
    painted = colors(win)
    assert painted["left red"] > 30 and painted["right red"] == 0, painted        # второй куб с тем же материалом не покраснел
    wait(lambda: any(text == "AT 240" for _l, text in win.lines), 20000)
    last = colors(win)
    assert last["right blue"] > 30 and last["left red"] > 30 and not errors(win), (last, errors(win))


@built
def test_unknown_field_is_a_clear_error(game, tmp_path):        # noqa: F811
    win, doc = game, game.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Bad.cs").write_text('public partial struct Bad : IComponent { int n; void Update() { if (++n == 5) Renderer.Set(default, "Colour", 1); } }')
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    presets.create(doc, "empty")
    win.inspector.add_component("Bad")
    play(win)
    wait(lambda: errors(win), 20000)
    assert any("Colour" in str(error) for error in errors(win)), errors(win)


@built
def test_code_changes_the_light(game, tmp_path):                 # noqa: F811
    win, doc = game, game.doc
    sun = next(entity_id for entity_id, entity in doc.data["scene"].items() if "Light" in entity["components"])
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Sunset.cs").write_text("""public partial struct Sunset : IComponent { public ObjectLink Sun; int n; void Update() { n++;
        if (n == 40) { Sun.Light.Color = Color.red; Sun.Light.Intensity = 3; } if (n == 20 || n == 140) Console.WriteLine("AT " + n); } }""")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    presets.create(doc, "empty")
    win.inspector.add_component("Sunset")
    doc.patch("x", "scene", doc.selection["scene"][0], ["components", "Sunset", "Sun"], sun)
    play(win)
    wait(lambda: any(text == "AT 20" for _l, text in win.lines), 20000)
    before = colors(win)
    wait(lambda: any(text == "AT 140" for _l, text in win.lines), 20000)
    after = colors(win)
    assert after["left red"] + after["right red"] > 4 * (before["left red"] + before["right red"]) + 30 and not errors(win), (before, after, errors(win))
    assert doc.data["scene"][sun]["components"]["Light"]["Color"] != "#ff0000"        # сцена в редакторе не тронута


@built
def test_find_by_name_and_debug_levels(game, tmp_path):          # noqa: F811
    win, doc = game, game.doc
    box = presets.create(doc, "cube")
    doc.edit("x", "scene", {box: {**doc.data["scene"][box], "name": "Treasure"}})
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Seek.cs").write_text("""public partial struct Seek : IComponent { int n; void Update() { if (++n != 10) return;
        var found = ObjectLink.Find("Treasure");
        Debug.Log("FOUND " + found.Name + " " + ObjectLink.Find("Nothing").Exists);
        Debug.LogWarning("CAREFUL"); Debug.LogError("BROKEN"); Debug.Assert(1 > 2, "MATH"); } }""")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    presets.create(doc, "empty")
    win.inspector.add_component("Seek")
    play(win)
    wait(lambda: any("MATH" in text for _l, text in win.lines), 20000)
    said = {text: level for level, text in win.lines}
    assert said["FOUND Treasure False"] == "INFO", said
    assert said["CAREFUL"] == "WARNING" and said["BROKEN"] == "ERROR" and said["Assert: MATH"] == "ERROR", said


@built
def test_time_scale_stops_the_world_but_not_real_time(game, tmp_path):      # noqa: F811
    win, doc = game, game.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Slow.cs").write_text("""public partial struct Slow : IComponent { int n; float world, real; void Update(in Time time) { n++;
        if (n == 20) Time.Scale = 0; if (n > 20) { world += time.Delta; real += time.UnscaledDelta; }
        if (n == 80) Console.WriteLine("SLOW " + (world == 0) + " " + (real > 0.05f)); } }""")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    presets.create(doc, "empty")
    win.inspector.add_component("Slow")
    play(win)
    wait(lambda: any(text.startswith("SLOW") for _l, text in win.lines), 20000)
    assert ("INFO", "SLOW True True") in win.lines, win.lines[-5:]

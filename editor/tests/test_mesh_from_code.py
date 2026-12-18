"""Меш из кода игры (MeshData) — для процедурного мира (её 14.12: «без создания меша мы не умеем создавать процедурный мир»)."""
from PyQt6.QtGui import QColor

from pg_editor.core import component_ops, presets
from test_engine import built, wait                              # noqa: F401
from test_play import errors, game, play                         # noqa: F401

HILL = """
public partial struct Hill : IComponent
{
    int n;

    void Update(ObjectLink self)
    {
        n++;
        if (n == 2)
        {
            // пирамида: вершина на высоте 3, основание 4 × 4
            var mesh = new MeshData();
            mesh.SetVertices([new(0, 3, 0), new(-2, 0, -2), new(2, 0, -2), new(2, 0, 2), new(-2, 0, 2)]);
            mesh.SetTriangles([0, 1, 2, 0, 2, 3, 0, 3, 4, 0, 4, 1]);       // снаружи — по часовой стрелке
            mesh.RecalculateNormals();
            self.MeshRenderer.SetMesh(mesh);
            self.MeshRenderer.Material.Color = new Color(1, 0, 0);
            Console.WriteLine($"MADE {mesh.VertexCount} {mesh.TriangleCount}");
        }
        if (n == 40)
        {
            bool hit = Physics.Raycast(new Vector3(1, 10, 0), new Vector3(0, -1, 0), out var found, 50);
            Console.WriteLine($"HIT {hit} {found.Point.Y:0.0}".Replace(',', '.'));
        }
        if (n == 60)
        {
            // тот же объект, новый меш: площадка на высоте 5
            var flat = new MeshData();
            flat.SetVertices([new(-2, 5, -2), new(-2, 5, 2), new(2, 5, 2), new(2, 5, -2)]);
            flat.SetTriangles([0, 1, 2, 0, 2, 3]);          // так площадка смотрит вниз…
            flat.FlipTriangles();                           // …а так — вверх: сверху по часовой стрелке
            self.MeshRenderer.SetMesh(flat);
        }
        if (n == 100)
        {
            bool hit = Physics.Raycast(new Vector3(1, 10, 0), new Vector3(0, -1, 0), out var found, 50);
            Console.WriteLine($"AGAIN {hit} {found.Point.Y:0.0}".Replace(',', '.'));
        }
        if (n == 41)
        {
            try
            {
                var bad = new MeshData();
                bad.SetVertices([new(0, 0, 0)]);
                bad.SetTriangles([0, 1, 2]);
                self.MeshRenderer.SetMesh(bad);
            }
            catch (InvalidOperationException e)
            {
                Console.WriteLine("BAD " + e.Message);
            }
        }
    }
}
"""


def reds(win):
    """Сколько красных точек на картинке игры."""
    image = win.game_view.image
    count = 0
    for x in range(0, image.width(), 3):
        for y in range(0, image.height(), 3):
            red, green, blue, _a = QColor(image.pixel(x, y)).getRgb()
            count += red > 120 and green < 70 and blue < 70
    return count


@built
def test_script_builds_a_mesh_that_is_drawn_and_solid(game, tmp_path):     # noqa: F811
    win, doc = game, game.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Hill.cs").write_text(HILL)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    for name in ("Ground", "Pony"):                             # чтобы луч и картинка видели только нашу пирамиду
        gone = next(entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] == name)
        doc.edit("remove", "scene", {gone: None})
    hill = presets.create(doc, "empty")
    component_ops.add(doc, [hill], "Collider")
    doc.patch("x", "scene", hill, ["components", "Collider", "Shape"], "Mesh")
    component_ops.add(doc, [hill], "Hill")
    assert "MeshRenderer" not in doc.data["scene"][hill]["components"]        # появится сам
    play(win)
    wait(lambda: any(text.startswith("BAD") for _l, text in win.lines), 30000)
    wait(lambda: reds(win) > 200, 20000)                        # пирамиду видно, и она красная
    wait(lambda: any(text.startswith("AGAIN") for _l, text in win.lines), 30000)
    said = [text for _l, text in win.lines]
    assert "MADE 5 4" in said
    hit = next(text for text in said if text.startswith("HIT"))
    assert hit.split()[1] == "True" and abs(float(hit.split()[2]) - 1.5) < .15, hit      # на склоне: 3 × (1 − 1/2)
    assert any("ссылается на вершину 1" in text for text in said), said[-5:]        # ошибка в данных названа словами
    again = next(text for text in said if text.startswith("AGAIN"))
    assert again.split()[1] == "True" and abs(float(again.split()[2]) - 5) < .1, again   # новый меш: и физика уже по нему
    assert not errors(win), errors(win)

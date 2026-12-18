"""MeshInstances: тысячи копий модели, которые ставит код игры."""
import json

import pytest

from test_engine import built, wait
from test_play import errors, game, pause, play                  # noqa: F401
from test_resident import red_box


@built
@pytest.mark.parametrize("data,red", [("1, 0, 0, 0", True), ("0, 0, 0, 0", False)])
def test_copies_from_code(game, tmp_path, data, red):            # noqa: F811
    """MeshInstances: копий нет в сцене, их ставит C#. Цвет берётся из чисел копии."""
    win = game
    red_box(tmp_path / "Box.gltf")
    nodes = {"s": {"type": "Surface", "x": 0, "y": 0, "values": {"Style": "Unlit"}}, "i": {"type": "InstanceData", "x": 0, "y": 0, "values": {}},
             "w": {"type": "link", "from": ["i", "RGB"], "to": ["s", "Color"]}}
    (tmp_path / "G.pgshader").write_text(json.dumps({"nodes": nodes}))
    (tmp_path / "G.pgmat").write_text(json.dumps({"Shader": "G.pgshader"}))
    for item in [entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony"]:
        win.doc.edit("x", "scene", {item: None})
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Forest.cs").write_text("""
public static class Forest
{
    private static MeshInstances? trees;

    [System] public static void Grow(in Time time)
    {
        if (trees is not null) return;
        trees = new MeshInstances("Box.gltf", "G.pgmat");
        var all = new MeshInstance[1000];
        for (int i = 0; i < all.Length; i++)
            all[i] = new MeshInstance(new Vector3(i %% 40 - 20, .2f, i / 40 - 12)) { Scale = new Vector3(.3f), Data = new Vector4(%s) };
        trees.Set(all);
        new MeshInstances("Nope.glb").Set(all);
    }
}
""" % data)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    play(win)
    wait(lambda: any(errors(win)), 20000)

    def reds():
        image = win.game_view.image
        return sum((color := image.pixelColor(x, y)).red() > 150 and color.green() < 60 for x in range(0, image.width(), 8) for y in range(0, image.height(), 8))
    if red:
        wait(lambda: reds() > 30, 20000)
    else:
        pause(3000)                     # шейдер успел собраться
        assert reds() == 0
    assert len(errors(win)) == 1 and "Nope.glb" in errors(win)[0]

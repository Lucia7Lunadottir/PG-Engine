"""Шейдеры кодом: файлы .pgsl. Тот же путь, что у Shader Graph: материал → движок."""
import json

import pytest
from PyQt6.QtGui import QColor

from test_assets import CENTRE, show
from test_engine import built, is_red, real                      # noqa: F401

RED = """// просто красный
Properties
{
    Color Paint = #ff0000;
}

Options { Style = Unlit; }

Surface
{
    Color = Paint;
}
"""


def code(folder, text, **own):
    (folder / "S.pgsl").write_text(text)
    (folder / "S.pgmat").write_text(json.dumps({"Shader": "S.pgsl", "Values": own}))


def middle(image):
    return QColor(image.pixel(CENTRE.toPoint()))


@built
def test_code_colours_the_object(real, tmp_path):                # noqa: F811
    code(tmp_path, RED)
    assert is_red(show(real, tmp_path, Material="S.pgmat"), CENTRE)
    code(tmp_path, RED, Paint="#00ff00")                         # материал меняет свойство, не трогая код
    real.refresh_files()
    color = middle(show(real, tmp_path, Material="S.pgmat"))
    assert color.green() > 150 and color.red() < 80, color.getRgb()


@built
def test_code_with_everything(real, tmp_path):                   # noqa: F811
    """Картинка, шум, время, свечение, сдвиг вершин — всё собирается, и куб виден."""
    from PIL import Image
    Image.new("RGB", (8, 8), (0, 0, 255)).save(tmp_path / "blue.png")
    code(tmp_path, """
Properties { Texture Main = "blue.png"; Float Speed = 0.5; Normal Bumps; Color Glow = #000000; }
Surface
{
    float2 uv = UV * 2 + float2(Time * Speed, 0);
    float3 picture = Main.Sample(uv).rgb;
    Color = picture * (0.5f + 0.5f * Noise(uv * 4));
    Normal = Bumps.Sample(uv);
    Roughness = 0.3;
    Metallic = Checker(uv) * 0;
    Emission = Glow + Fresnel(3) * 0;
}
Vertex { Offset = float3(0, sin(Time + WorldPosition.x) * 0.0f, 0); }
""")
    color = middle(show(real, tmp_path, Material="S.pgmat"))
    assert color.blue() > color.red() + 40 and color.blue() > color.green() + 40, color.getRgb()


@built
@pytest.mark.parametrize("bad", ["", "Surface { Color = nonsense(; }", "Properties { Wrong }", "Surface {"])
def test_bad_code_does_not_crash(real, tmp_path, bad):           # noqa: F811
    code(tmp_path, bad)
    assert middle(show(real, tmp_path, Material="S.pgmat")).isValid()


# --- редактор ----------------------------------------------------------------------------------------
def test_properties_become_material_fields():
    from pg_editor.core.assets import shader_code
    text = shader_code.STARTER + "\n// Float Hidden = 3;\n"
    fields = {property.name: property for property in shader_code.properties(text)}
    assert list(fields) == ["Tint", "Speed", "Main"]
    assert (fields["Tint"].kind, fields["Tint"].default) == ("color", "#ffffff")
    assert (fields["Speed"].kind, fields["Speed"].default) == ("float", .2)
    assert fields["Main"].kind == "file"
    surface = {field.name: field for field in shader_code.surface(text)}
    assert surface["Style"].default == "Lit" and surface["Color"].locked and not surface["Metallic"].locked


def test_new_code_shader_from_project_menu(win, tmp_path, monkeypatch):
    from pg_editor.app import project_menu
    renamed = []
    monkeypatch.setattr(win.files, "rename", renamed.append)
    win.files.set_root(tmp_path)
    shaders = next(item for item in project_menu.items(win.files, None) if item["items"])       # «Шейдер ▸»: графом или кодом
    code = shaders["items"][1]
    assert project_menu.run(win.files, code["do"], code["arg"], None)
    made = tmp_path / "Shader.pgsl"
    assert made.exists() and renamed == [str(made)] and "Surface" in made.read_text()


def test_material_lists_and_shows_code_shader(win, tmp_path):
    from pg_editor.app import graphs
    from pg_editor.core import schema
    win.workspace.make_project(tmp_path)
    (tmp_path / "Lava.pgsl").write_text("Properties { Color Hot = #ff4400; }\nSurface { Color = Hot; }\n")
    next(widget for widget in win.findChildren(graphs.ShaderActions)).learn_code()
    assert [field.name for field in schema.SHADERS["Lava.pgsl"]] == ["Hot"]


@built
def test_code_sees_depth_behind_like_the_graph(real, tmp_path):  # noqa: F811
    """SceneDepth и SceneColor в коде — как узлы графа (её вода 10.12): глубже дно — светлее."""
    from test_shaders import scene
    (tmp_path / "Back.pgmat").write_text(json.dumps({"Style": "Unlit", "Color": "#ff0000"}))
    code(tmp_path, "Options { Style = Unlit; Blend = Transparent; }\nSurface { Color = float3(SceneDepth * 0.125, SceneColor(float2(0, 0)).r * 0, 0); }\n")
    far = middle(scene(real, tmp_path, (-2, 3, "Back.pgmat"), (2, 2, "S.pgmat"))).lightness()
    near = middle(scene(real, tmp_path, (1, 3, "Back.pgmat"), (2, 2, "S.pgmat"))).lightness()
    assert 10 < near < far - 30 < 225, (near, far)

"""Картинка материала из файла .pgmat: шарик с его цветом, текстурой, свечением и шейдером."""
from pathlib import Path

from .. import schema
from . import shader_files
from .graph_preview import GraphPreview
from .preview_ball import linear, to_image
from .preview_extras import LookExtras


def picture(values, project, textures=None, size=96, nodes=None):
    """Шарик материала из файла .pgmat. nodes — граф его шейдера."""
    found = next((node_key for node_key in sorted(nodes or {}) if nodes[node_key]["type"] == "Surface"), None)
    if found:
        return GraphPreview(nodes, project, textures, size, own=values.get("Values")).surface(found, values.get("Surface"))
    graph_preview = GraphPreview({}, project, textures, size)
    look = {**schema.defaults(schema.MATERIAL), **values}
    uv = graph_preview.uv * float(look["Tiling"])
    bump = (graph_preview.read(look["NormalMap"], uv, True)[..., :3] * 2 - 1) * (float(look["NormalStrength"]), float(look["NormalStrength"]), 1) if look["NormalMap"] else graph_preview.fill(0, 0, 1)
    paint = graph_preview.read(look["Texture"], uv)
    color, alpha = graph_preview.ball.lit(graph_preview.fill(*linear(look["Color"])) * paint[..., :3], graph_preview.fill(look["Metallic"]), graph_preview.fill(look["Roughness"]), graph_preview.fill(*linear(look["Emission"])) * float(look["EmissionPower"]),
                   graph_preview.fill(look["Opacity"]) if look["Blend"] != "Opaque" else graph_preview.fill(1), bump, look["Style"])
    color, alpha = LookExtras(look, graph_preview.ball, lambda path: graph_preview.read(path, uv) if path else None).apply(color, alpha)
    return to_image(color, alpha)


def ball(values, path, size=96):
    """Шарик материала по его значениям; path — файл .pgmat (от него ищется папка проекта: пути в материале — от неё).
    Шейдер кодом (.pgsl) не нарисовать — шарик его цвета; испорченный граф — тоже по цвету, а не пусто."""
    path = Path(path)
    nodes = None
    shader = values.get("Shader", "")
    home = next((parent for parent in path.parents if any(values.get(field) and (parent / values[field]).is_file() for field in ("Shader", "Texture", "NormalMap"))), path.parent)
    if shader and (home / shader).is_file() and not shader.lower().endswith(".pgsl"):
        try:
            nodes = shader_files.load(home / shader)
        except ValueError:
            nodes = None
    return picture(values, home, size=size, nodes=nodes)

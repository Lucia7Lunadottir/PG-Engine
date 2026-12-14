"""Картинка материала из файла .pgmat: шарик с его цветом, текстурой, свечением и шейдером."""
from pathlib import Path

from .. import schema
from . import shader_files
from .graph_preview import GraphPreview
from .preview_ball import linear, to_image
from .preview_extras import LookExtras


def picture(values, project, textures=None, size=96, nodes=None):
    """Шарик материала из файла .pgmat. nodes — граф его шейдера."""
    found = next((i for i in sorted(nodes or {}) if nodes[i]["type"] == "Surface"), None)
    if found:
        return GraphPreview(nodes, project, textures, size, own=values.get("Values")).surface(found, values.get("Surface"))
    p = GraphPreview({}, project, textures, size)
    look = {**schema.defaults(schema.MATERIAL), **values}
    uv = p.uv * float(look["Tiling"])
    bump = (p.read(look["NormalMap"], uv, True)[..., :3] * 2 - 1) * (float(look["NormalStrength"]), float(look["NormalStrength"]), 1) if look["NormalMap"] else p.fill(0, 0, 1)
    paint = p.read(look["Texture"], uv)
    color, alpha = p.ball.lit(p.fill(*linear(look["Color"])) * paint[..., :3], p.fill(look["Metallic"]), p.fill(look["Roughness"]), p.fill(*linear(look["Emission"])) * float(look["EmissionPower"]),
                   p.fill(look["Opacity"]) if look["Blend"] != "Opaque" else p.fill(1), bump, look["Style"])
    color, alpha = LookExtras(look, p.ball, lambda path: p.read(path, uv) if path else None).apply(color, alpha)
    return to_image(color, alpha)


def ball(values, path, size=96):
    """Шарик материала по его значениям; path — файл .pgmat (от него ищется папка проекта: пути в материале — от неё).
    Шейдер кодом (.pgsl) не нарисовать — шарик его цвета; испорченный граф — тоже по цвету, а не пусто."""
    path = Path(path)
    nodes = None
    shader = values.get("Shader", "")
    home = next((p for p in path.parents if any(values.get(k) and (p / values[k]).is_file() for k in ("Shader", "Texture", "NormalMap"))), path.parent)
    if shader and (home / shader).is_file() and not shader.lower().endswith(".pgsl"):
        try:
            nodes = shader_files.load(home / shader)
        except ValueError:
            nodes = None
    return picture(values, home, size=size, nodes=nodes)

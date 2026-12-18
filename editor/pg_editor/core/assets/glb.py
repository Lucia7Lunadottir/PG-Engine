"""Что лежит внутри .glb: материалы и картинки. Саму модель читает движок."""
from dataclasses import dataclass, field
import json
import struct

JSON_CHUNK = 0x4E4F534A
BIN_CHUNK = 0x004E4942
SUFFIX = {"image/png": ".png", "image/jpeg": ".jpg"}


@dataclass
class GlbMaterial:
    name: str
    values: dict                # значения для .pgmat, без картинки
    image: int | None = None


@dataclass
class Glb:
    materials: list = field(default_factory=list)
    images: dict = field(default_factory=dict)      # номер -> (расширение, байты)


def _hex(rgb):
    """Цвет glTF линейный, а «#rrggbb» — нет."""
    def channel(value):
        value = min(1.0, max(0.0, float(value)))
        return round(255 * (value * 12.92 if value <= .0031308 else 1.055 * value ** (1 / 2.4) - .055))
    return "#{:02x}{:02x}{:02x}".format(*(channel(value) for value in rgb))


def _chunks(data):
    magic, _version, size = struct.unpack_from("<III", data)
    if magic != 0x46546C67 or size > len(data):
        raise ValueError("not a .glb file")
    at = 12
    result = {}
    while at + 8 <= size:
        length, kind = struct.unpack_from("<II", data, at)
        result.setdefault(kind, data[at + 8:at + 8 + length])
        at += 8 + length
    return json.loads(result[JSON_CHUNK]), result.get(BIN_CHUNK, b"")


def read(path):
    """ValueError, если файл испорчен."""
    try:
        with open(path, "rb") as file:
            tree, binary = _chunks(file.read())
        result = Glb()
        for number, image in enumerate(tree.get("images", [])):
            if "bufferView" in image and image.get("mimeType") in SUFFIX:
                view = tree["bufferViews"][image["bufferView"]]
                start = view.get("byteOffset", 0)
                result.images[number] = (SUFFIX[image["mimeType"]], binary[start:start + view["byteLength"]])
        for number, material in enumerate(tree.get("materials", [])):
            result.materials.append(_material(tree, number, material))
        return result
    except (KeyError, IndexError, TypeError, struct.error, UnicodeDecodeError) as error:
        raise ValueError(f"bad .glb: {error!r}") from error


def _tree(path):
    """Оглавление файла. Сама модель не читается: она бывает огромной."""
    try:
        with open(path, "rb") as file:
            head = file.read(20)
            size, kind = struct.unpack_from("<II", head, 12)
            if head[:4] != b"glTF" or kind != JSON_CHUNK:
                raise ValueError("not a .glb file")
            return json.loads(file.read(size))
    except struct.error as error:
        raise ValueError(f"bad .glb: {error!r}") from error


def shapes(path):
    """Названия фигур мимики (BlendShapes) в том же порядке, что и в движке."""
    names = []
    try:
        for mesh in _tree(path).get("meshes", []):
            count = max((len(primitive.get("targets", ())) for primitive in mesh["primitives"]), default=0)
            own = (mesh.get("extras") or {}).get("targetNames") or []
            names += [own[step] if step < len(own) else f"Shape {step + 1}" for step in range(count)]
    except (KeyError, AttributeError, TypeError) as error:
        raise ValueError(f"bad .glb: {error!r}") from error
    return list(dict.fromkeys(names))


def _bare(tree):
    """Узлы с деталями без материала (ствол дерева из FBX): им материал дают слотом по имени узла — движок понимает и так."""
    meshes = tree.get("meshes", [])
    return [node.get("name") or f"Node {index}" for index, node in enumerate(tree.get("nodes", []))
            if "mesh" in node and any("material" not in primitive for primitive in meshes[node["mesh"]]["primitives"])]


def contents(path):
    """Что внутри модели: для паспорта и «Свойств»."""
    tree = _tree(path)

    def size(primitive):
        at = primitive.get("indices", primitive["attributes"]["POSITION"])
        return tree["accessors"][at]["count"] // 3
    try:
        return {"meshes": {mesh.get("name") or f"Mesh {index + 1}": sum(map(size, mesh["primitives"])) for index, mesh in enumerate(tree.get("meshes", []))},
                "materials": [material.get("name") or f"Material {index + 1}" for index, material in enumerate(tree.get("materials", []))],
                "bones": max((len(skin["joints"]) for skin in tree.get("skins", [])), default=0),
                "bare": _bare(tree),
                "clips": animations(path), "shapes": shapes(path)}
    except (KeyError, IndexError, TypeError, AttributeError) as error:
        raise ValueError(f"bad .glb: {error!r}") from error


def mesh_nodes(path):
    """Узлы модели, у которых есть сетка, — в порядке файла (детали для уровней LOD)."""
    tree = _tree(path)
    try:
        return [node.get("name") or f"Node {index + 1}" for index, node in enumerate(tree.get("nodes", [])) if "mesh" in node]
    except (KeyError, TypeError, AttributeError) as error:
        raise ValueError(f"bad .glb: {error!r}") from error


def bones(path):
    """[(кость, родитель или None)], родитель всегда раньше."""
    tree = _tree(path)
    result = []
    try:
        nodes = tree.get("nodes", [])
        joints = {joint for skin in tree.get("skins", []) for joint in skin["joints"]}
        above = {child: index for index, node in enumerate(nodes) for child in node.get("children", ())}
        names = {joint: nodes[joint].get("name") or f"Bone {joint}" for joint in joints}
        line = [joint for joint in sorted(joints) if above.get(joint) not in joints]
        while line:
            joint_index = line.pop(0)
            result.append((names[joint_index], names.get(above.get(joint_index))))
            line = [child for child in nodes[joint_index].get("children", ()) if child in joints] + line
    except (KeyError, IndexError, TypeError, AttributeError) as error:
        raise ValueError(f"bad .glb: {error!r}") from error
    return result


def animations(path):
    """Названия клипов."""
    try:
        return [animation.get("name") or f"Clip {index + 1}" for index, animation in enumerate(_tree(path).get("animations", []))]
    except (AttributeError, TypeError) as error:
        raise ValueError(f"bad .glb: {error!r}") from error


def _material(tree, number, material):
    look = material.get("pbrMetallicRoughness", {})
    color = look.get("baseColorFactor", [1, 1, 1, 1])
    glow = material.get("emissiveFactor", [0, 0, 0])
    values = {"Color": _hex(color[:3]), "Metallic": float(look.get("metallicFactor", 1)), "Roughness": float(look.get("roughnessFactor", 1)),
              "Opacity": float(color[3]) if material.get("alphaMode") == "BLEND" else 1.0}
    if any(glow):
        values |= {"Emission": _hex(glow), "EmissionPower": 1.0}
    texture = look.get("baseColorTexture")
    image = tree["textures"][texture["index"]].get("source") if texture else None
    return GlbMaterial(material.get("name") or f"Material {number + 1}", values, image)

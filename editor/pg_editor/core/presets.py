"""Готовые объекты для меню «Создать»: имя -> компоненты и нестандартные значения."""
from . import schema
from .document import new_id


HEROES = {"ThirdPersonMovement", "FirstPersonMovement"}


def _primitive(mesh):
    return mesh, {"MeshRenderer": {"Mesh": mesh}, "Collider": {"Shape": {"Sphere": "Sphere", "Capsule": "Capsule", "Cylinder": "Cylinder"}.get(mesh, "Box")}}


# группа меню -> {имя: (название объекта, компоненты)}
GROUPS = {
    "primitive": {mesh.lower(): _primitive(mesh) for mesh in ("Cube", "Sphere", "Capsule", "Cylinder", "Cone", "Torus", "Plane")},
    "light": {
        "light": ("Light", {"Light": {}}),
        "sky": ("Sky", {"Sky": {}}),
        "light_zone": ("Light Zone", {"LightZone": {}}),
        "dark_zone": ("Darkness Zone", {"LightZone": {"Mode": "Darkness", "Color": "#5a5f9e"}}),
        "fog": ("Volumetric Fog", {"VolumetricFog": {}}),
        "post": ("Post Processing", {"PostProcessing": {}}),
        "lamp": ("Lamp", {"Light": {"Type": "Point"}}),
        "spot": ("Spotlight", {"Light": {"Type": "Spot", "Range": 20}}),
    },
    "world": {
        "terrain": ("Terrain", {"Terrain": {}}),
        "tree": ("Tree", {"MeshRenderer": {"Mesh": "Tree", "Color": "#5fa36a"}, "ShadowProxy": {"Shape": "Tree"}}),
    },
    "game": {
        "empty": ("Entity", {}),
        "model": ("Model", {"MeshRenderer": {"Color": "#ffffff"}}),
        "camera": ("Camera", {"Camera": {}}),
        "vcam": ("Virtual Camera", {"VirtualCamera": {}}),
        "vcam_orbit": ("Free Look Camera", {"VirtualCamera": {"PositionControl": "OrbitalFollow", "OrbitStyle": "ThreeRing", "AvoidObstacles": True}}),
        "vcam_third": ("Third Person Camera", {"VirtualCamera": {"PositionControl": "ThirdPersonFollow", "RotationControl": "None", "AvoidObstacles": True}}),
        "target_group": ("Target Group", {"TargetGroup": {}}),
        "pony": ("Pony", {"MeshRenderer": {"Mesh": "Pony"}, "Rig": {}, "Collider": {"Shape": "Capsule"}}),
        "hero3": ("Hero", {"MeshRenderer": {"Mesh": "Pony"}, "ThirdPersonMovement": {}}),
        "hero1": ("Hero", {"MeshRenderer": {"Mesh": "Pony"}, "FirstPersonMovement": {}}),
        "crowd": ("Crowd", {"Crowd": {}, "MeshRenderer": {"Mesh": "Pony"}, "VatAnimation": {}}),
    },
}
PRESETS = {name: preset for group in GROUPS.values() for name, preset in group.items()}


def _record(doc, name, parent, components, folder=False):
    return {"name": name, "parent": parent, "active": True, "folder": folder,
            "order": doc.next_order("scene"), "components": components}


def make(doc, preset, parent=None):
    name, parts = PRESETS[preset]
    return _record(doc, name, parent, {
        c: {**schema.defaults(schema.COMPONENTS[c]), **values} for c, values in {"Transform": {}, **parts}.items()})


def make_folder(doc, name, parent=None):
    """Папка — только для порядка в редакторе: у неё нет компонентов, в игре её не существует."""
    return _record(doc, name, parent, {}, folder=True)


def add(doc, record):
    item_id = new_id()
    doc.edit("edit.create", "scene", {item_id: record})
    doc.select("scene", [item_id])
    return item_id


def create(doc, preset, parent=None):
    return add(doc, make(doc, preset, parent))


def find_or_create(doc, preset):
    """Выделить то, что в сцене одно на всех (небо, туман); нет — создать."""
    component = next(iter(PRESETS[preset][1]))
    found = next((i for i, e in doc.data["scene"].items() if component in e["components"]), None)
    if found is None:
        return create(doc, preset)
    doc.select("scene", [found])
    return found


ENVIRONMENT = ("sky", "fog", "post")


def starter(doc):
    """Сцена, с которой начинается новый проект."""
    data = {"scene": {}}
    for order, (preset, pos, rot) in enumerate((("camera", [0, 3, 8], [-15, 0, 0]),
                                                ("light", [3, 6, 2], [-50, 30, 0]),
                                                ("sky", [0, 0, 0], [0, 0, 0]),
                                                ("plane", [0, 0, 0], [0, 0, 0]),
                                                ("pony", [0, 0.5, 0], [0, 0, 0]))):
        item = make(doc, preset)
        item["order"] = order
        item["components"]["Transform"].update(Position=pos, Rotation=rot)
        if preset == "plane":
            item["name"], item["components"]["MeshRenderer"]["Color"] = "Ground", "#8a9a7b"
        data["scene"][new_id()] = item
    return data

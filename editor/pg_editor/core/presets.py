"""Готовые объекты для меню «Создать»: имя -> компоненты и нестандартные значения."""
from . import schema, ui_presets
from .document import new_id


HEROES = {"ThirdPersonMovement", "FirstPersonMovement"}


def _primitive(mesh):
    """Готовая фигура меню «Создать»: сетка и подходящий коллайдер (шар — Sphere, остальное — Box)."""
    return mesh, {"MeshRenderer": {"Mesh": mesh}, "Collider": {"Shape": {"Sphere": "Sphere", "Capsule": "Capsule", "Cylinder": "Cylinder"}.get(mesh, "Box")}}


def _hero(movement):
    """Герой с выбранным способом движения и всем, что ему нужно."""
    return "Hero", {"MeshRenderer": {"Mesh": "Pony"}, movement: {}, **{name: {} for name in schema.COMPONENT_NEEDS[movement]}}


# группа меню -> {имя: (название объекта, компоненты)}
GROUPS = {
    "primitive": {mesh.lower(): _primitive(mesh) for mesh in ("Cube", "Sphere", "Capsule", "Cylinder", "Cone", "Torus", "Plane")},
    "light": {
        "light": ("Light", {"Light": {}}),
        "sky": ("Sky", {"Sky": {}}),
        "light_probes": ("Light Probes", {"Transform": {"Position": [0, 3, 0]}, "LightProbes": {}}),
        "reflection_probe": ("Reflection Probe", {"Transform": {"Position": [0, 2.5, 0]}, "ReflectionProbe": {}}),
        "light_zone": ("Light Zone", {"LightZone": {}}),
        "dark_zone": ("Darkness Zone", {"LightZone": {"Mode": "Darkness", "Color": "#5a5f9e"}}),
        "fog": ("Volumetric Fog", {"VolumetricFog": {}}),
        "post": ("Post Processing", {"PostProcessing": {}}),
        "lamp": ("Lamp", {"Light": {"Type": "Point"}}),
        "spot": ("Spotlight", {"Light": {"Type": "Spot", "Range": 20}}),
    },
    "world": {
        "terrain": ("Terrain", {"Terrain": {}}),
        "trees": ("Trees", {"Trees": {}}),
        "scatter": ("Scatter", {"Scatter": {}}),
        "road": ("Road", {"TerrainSpline": {"Mode": "Road", "Layer": 3}}),
        "river": ("River", {"TerrainSpline": {"Mode": "River", "Width": 8, "Layer": 2}}),
        "water": ("Water", {"Transform": {"Scale": [10, 1, 10]}, "Water": {}}),
        "decal": ("Decal", {"Transform": {"Position": [0, 0.5, 0]}, "Decal": {}}),
        "area": ("Area", {"TerrainSpline": {"Mode": "Mask", "Closed": True, "Falloff": 2, "Layer": 2}}),
        "door": ("Door", {"Transform": {"Position": [0, 1, 0], "Scale": [1, 2, 0.1]}, "MeshRenderer": {"Mesh": "Cube", "Color": "#a8794f"}, "Collider": {}, "Door": {}}),
        "nav_mesh": ("Navigation", {"NavMesh": {}}),
        "tree": ("Tree", {"MeshRenderer": {"Mesh": "Tree", "Color": "#5fa36a"}, "ShadowProxy": {"Shape": "Tree"}}),
    },
    "camera": {
        "camera": ("Camera", {"Camera": {}}),
        "vcam": ("Virtual Camera", {"VirtualCamera": {}}),
        "vcam_orbit": ("Free Look Camera", {"VirtualCamera": {"PositionControl": "OrbitalFollow", "OrbitStyle": "ThreeRing", "AvoidObstacles": True}}),
        "vcam_third": ("Third Person Camera", {"VirtualCamera": {"PositionControl": "ThirdPersonFollow", "RotationControl": "None", "AvoidObstacles": True}}),
        "vcam_rail": ("Camera Rail", {"CameraPath": {}}),
        "clear_shot": ("Clear Shot", {"CameraManager": {"Mode": "ClearShot"}}),
        "state_cameras": ("State Cameras", {"CameraManager": {"Mode": "StateDriven"}}),
        "camera_sequence": ("Camera Sequence", {"CameraManager": {"Mode": "Sequencer"}}),
        "target_group": ("Target Group", {"TargetGroup": {}}),
    },
    "audio": {
        "sound": ("Sound", {"AudioSource": {}}),
        "music": ("Music", {"AudioSource": {"Group": "Music", "Loop": True, "Spatial": False}}),
        "music_zone": ("Music Zone", {"Transform": {"Scale": [10, 5, 10]}, "MusicZone": {}}),
        "reverb_zone": ("Reverb Zone", {"Transform": {"Scale": [10, 5, 10]}, "ReverbZone": {}}),
    },
    "game": {
        "empty": ("Entity", {}),
        "model": ("Model", {"MeshRenderer": {"Color": "#ffffff"}}),
        "pony": ("Pony", {"MeshRenderer": {"Mesh": "Pony"}, "Collider": {"Shape": "Capsule"}}),
        "hero3": _hero("ThirdPersonMovement"),
        "hero1": _hero("FirstPersonMovement"),
        "walker": ("Walker", {"MeshRenderer": {"Mesh": "Pony", "Color": "#c9822f"}, "NavAgent": {}}),
        "particles": ("Particles", {"ParticleSystem": {}}),
        "vfx": ("Visual Effect", {"VisualEffect": {}}),
        "crowd": ("Crowd", {"Crowd": {}, "MeshRenderer": {"Mesh": "Pony"}, "VatAnimation": {}}),
    },
    "2d": {
        "sprite": ("Sprite", {"SpriteRenderer": {}}),
        "camera_2d": ("2D Camera", {"Transform": {"Position": [0, 0, 10]}, "Camera": {"Orthographic": True}}),
        "box_2d": ("Box 2D", {"SpriteRenderer": {"Color": "#e5a35a"}, "Collider2D": {}, "Rigidbody2D": {}}),
        "tilemap": ("Tilemap", {"Tilemap": {}}),
        "hero_2d": ("Hero 2D", {"Transform": {"Scale": [0.8, 1.2, 1]}, "SpriteRenderer": {"Color": "#8aadf4"}, "Collider2D": {"Friction": 0.0},
                                "Rigidbody2D": {"FreezeRotation": True}, "PlatformerMovement2D": {}}),
        "hero_top_down": ("Hero 2D Top Down", {"Transform": {"Scale": [0.8, 0.8, 1]}, "SpriteRenderer": {"Color": "#8aadf4"}, "Collider2D": {"Shape": "Circle"},
                                               "Rigidbody2D": {"GravityScale": 0.0, "FreezeRotation": True}, "TopDownMovement2D": {}}),
        "enemy_2d": ("Enemy 2D", {"Transform": {"Scale": [0.8, 1.2, 1]}, "SpriteRenderer": {"Color": "#ed8796"}, "Collider2D": {"Friction": 0.0},
                                  "Rigidbody2D": {"FreezeRotation": True}, "PlatformerMovement2D": {"Speed": 4.0}, "NavAgent2D": {}}),
        "enemy_top_down": ("Enemy 2D Top Down", {"Transform": {"Scale": [0.8, 0.8, 1]}, "SpriteRenderer": {"Color": "#ed8796"}, "Collider2D": {"Shape": "Circle"},
                                                 "Rigidbody2D": {"GravityScale": 0.0, "FreezeRotation": True}, "TopDownMovement2D": {"Speed": 3.5}, "NavAgent2D": {}}),
        "follow_camera_2d": ("2D Follow Camera", {"VirtualCamera": {"PositionControl": "Follow", "RotationControl": "None", "Offset": [0, 1, 10]}}),
        "light_2d": ("Light 2D", {"Light2D": {"Color": "#ffd9a0"}}),
        "spot_2d": ("Spot Light 2D", {"Light2D": {"Type": "Spot", "Radius": 6.0}}),
        "global_light_2d": ("Global Light 2D", {"Light2D": {"Type": "Global", "Intensity": 0.4}}),
        "skinned_sprite": ("Skinned Sprite", {"SpriteRenderer": {}, "SpriteSkin": {}}),
        "bone_2d": ("Bone 2D", {"Bone2D": {}}),
        "edge": ("Edge", {"Edge": {}}),
        "ground_2d": ("Ground 2D", {"Transform": {"Position": [0, -3, 0], "Scale": [12, 1, 1]}, "SpriteRenderer": {"Color": "#8a9a7b"}, "Collider2D": {}}),
    },
}
GROUPS["ui"] = {name: (spec[0], spec[1]) for name, spec in ui_presets.ELEMENTS.items()}
PRESETS = {name: preset for group in GROUPS.values() for name, preset in group.items()}


def menu_groups():
    """Что показывает меню «Создать»: {группа: [имена]} — заготовки и готовые меню игры (ui_templates) в «Интерфейсе»."""
    from . import ui_templates          # шаблонам нужны поля компонентов: грузить их только для меню
    return {group: [*names, *(ui_templates.TEMPLATES if group == "ui" else ())] for group, names in GROUPS.items()}


def _record(doc, name, parent, components, folder=False):
    """Пустая запись объекта сцены: имя, родитель, включён, в конце списка."""
    return {"name": name, "parent": parent, "active": True, "folder": folder,
            "order": doc.next_order("scene"), "components": components}


def make(doc, preset, parent=None):
    """Запись объекта по готовому образцу (PRESETS) — ещё не в сцене. Поля компонентов — по умолчанию плюс образец."""
    name, parts = PRESETS[preset]
    return _record(doc, name, parent, {
        key: {**schema.defaults(schema.COMPONENTS[key]), **values} for key, values in {"Transform": {}, **parts}.items()})


def make_folder(doc, name, parent=None):
    """Папка — только для порядка в редакторе: у неё нет компонентов, в игре её не существует."""
    return _record(doc, name, parent, {}, folder=True)


def add(doc, record):
    """Положить запись в сцену (одна отмена) и выделить. Возвращает id."""
    item_id = new_id()
    doc.edit("edit.create", "scene", {item_id: record})
    doc.select("scene", [item_id])
    return item_id


# заготовки из нескольких объектов: имя -> [(заготовка ребёнка, имя, место)]
CHILDREN = {"vcam_rail": [("empty", f"Point {step + 1}", [step * 4 - 6, 3, 8 - abs(step * 2 - 3)]) for step in range(4)],
            **{name: [("vcam", f"Camera {step + 1}", [step * 4 - 2, 3, 8]) for step in range(2)] for name in ("clear_shot", "state_cameras", "camera_sequence")},
            # сплайны земли: точки — дети, двигаются обычным перемещением
            "road": [("empty", f"Point {step + 1}", [step * 10 - 15, 0, (step % 2) * 6 - 3]) for step in range(4)],
            "river": [("empty", f"Point {step + 1}", [step * 12 - 18, 0, (step % 2) * 8 - 4]) for step in range(4)],
            "area": [("empty", f"Point {index + 1}", place) for index, place in enumerate([[-8, 0, -8], [8, 0, -8], [8, 0, 8], [-8, 0, 8]])]}


EDGES = ("edge", "ui_edge")         # связи: выделены два объекта — связь сразу от первого ко второму


def _linked(doc):
    """Два выделенных объекта сцены — (откуда, куда); иначе None."""
    chosen = [item for item in doc.selection["scene"] if item in doc.data["scene"]]
    return tuple(chosen) if len(chosen) == 2 else None


def create(doc, preset, parent=None):
    """Пункт меню «Создать»: объект, элемент интерфейса или образец с детьми (CHILDREN) — одной отменой."""
    linked = _linked(doc) if preset in EDGES else None
    if preset in ui_presets.ELEMENTS:
        if linked:                      # связь кладётся рядом с тем, что связывает: в их общего родителя
            return ui_presets.create(doc, preset, parent or doc.data["scene"][linked[0]].get("parent"), values={"Edge": {"From": linked[0], "To": linked[1]}})
        return ui_presets.create(doc, preset, parent)
    if preset not in CHILDREN:
        item = make(doc, preset, parent)
        if linked:
            item["components"]["Edge"].update(From=linked[0], To=linked[1])
        if preset in ("follow_camera_2d", "enemy_2d", "enemy_top_down"):        # камера и враги сразу знают 2D-героя сцены
            scene = {**doc.data["scene"], "": item}
            _follow_hero(scene)
        return add(doc, item)
    root = new_id()
    records = {}
    records[root] = make(doc, preset, parent)
    for index, (child, name, place) in enumerate(CHILDREN[preset], 1):
        item = make(doc, child, root)
        item["name"], item["order"] = name, records[root]["order"] + index
        item["components"]["Transform"]["Position"] = [float(coordinate) for coordinate in place]
        records[new_id()] = item
    doc.edit("edit.create", "scene", records)
    doc.select("scene", [root])
    return root


def find_or_create(doc, preset):
    """Выделить то, что в сцене одно на всех (небо, туман); нет — создать."""
    component = next(iter(PRESETS[preset][1]))
    found = next((entity_id for entity_id, entity in doc.data["scene"].items() if component in entity["components"]), None)
    if found is None:
        return create(doc, preset)
    doc.select("scene", [found])
    return found


ENVIRONMENT = ("sky", "fog", "post")


STARTER = (("camera", [0, 3, 8], [-15, 0, 0]), ("light", [3, 6, 2], [-50, 30, 0]), ("sky", [0, 0, 0], [0, 0, 0]),
           ("plane", [0, 0, 0], [0, 0, 0]), ("pony", [0, 0.5, 0], [0, 0, 0]))
STARTER_2D = (("camera_2d", [0, 0, 10], [0, 0, 0]), ("sky", [0, 0, 0], [0, 0, 0]), ("ground_2d", [0, -3, 0], [0, 0, 0]), ("box_2d", [3, 1, 0], [0, 0, 0]),
              ("hero_2d", [0, -1, 0], [0, 0, 0]), ("follow_camera_2d", [0, 0, 10], [0, 0, 0]))
TEMPLATES = {"3d": STARTER, "2d": STARTER_2D, "empty": STARTER[:3]}        # шаблоны нового проекта в лаунчере: 3D, 2D и пустой


def _follow_hero(scene):
    """Камера за героем и враги 2D сразу знают героя сцены (героя ведёт игрок: у него нет NavAgent2D)."""
    hero = next((key for key, item in scene.items()
                 if {"PlatformerMovement2D", "TopDownMovement2D"} & set(item["components"]) and "NavAgent2D" not in item["components"]), None)
    if not hero:
        return
    for item in scene.values():
        follow = item["components"].get("VirtualCamera")
        if follow is not None and follow.get("PositionControl") == "Follow" and not follow.get("Follow"):
            follow["Follow"] = hero
        agent = item["components"].get("NavAgent2D")
        if agent is not None and not agent.get("Follow"):
            agent["Follow"] = hero


def starter(doc, template="3d"):
    """Сцена, с которой начинается новый проект."""
    data = {"scene": {}}
    for order, (preset, pos, rot) in enumerate(TEMPLATES.get(template, STARTER)):
        item = make(doc, preset)
        item["order"] = order
        item["components"]["Transform"].update(Position=pos, Rotation=rot)
        if preset == "plane":
            item["name"], item["components"]["MeshRenderer"]["Color"] = "Ground", "#8a9a7b"
        data["scene"][new_id()] = item
    _follow_hero(data["scene"])
    return data

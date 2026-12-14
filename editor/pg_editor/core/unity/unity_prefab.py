"""Префаб Unity с частицами -> наш префаб. Переводятся объекты, их места и Particle System; остальные компоненты называются в lost.

У Unity ось Z смотрит от камеры, у нас — к ней: места и повороты отражаются. Струя в Unity летит вдоль Z, у нас — вдоль Y.
"""
from pathlib import Path
import shutil

import numpy as np
from PyQt6.QtGui import QImage, QQuaternion, QVector3D

from .. import schema, transforms as tf
from . import unity_particles as particles
from ..document import new_id
from .unity_yaml import Library, documents, link, number, vector

SUFFIX = ".prefab"
OBJECT = "1"
PLACE = "4"
SYSTEM = "198"
RENDERER = "199"
RECT = "224"
KNOWN = {OBJECT, PLACE, SYSTEM, RENDERER, RECT}
PLAIN = (".png", ".jpg", ".jpeg", ".tga", ".bmp")
JET = QQuaternion.fromAxisAndAngle(1, 0, 0, -90)            # наша струя вверх -> вперёд, как в Unity


def turn(x, y, z, w):
    return QQuaternion(w, -x, -y, z)


def euler_turn(x, y, z):
    """Углы Unity: сначала Z, потом X, потом Y."""
    axis = QQuaternion.fromAxisAndAngle
    q = axis(0, 1, 0, y) * axis(1, 0, 0, x) * axis(0, 0, 1, z)
    return turn(q.x(), q.y(), q.z(), q.scalar())


def cut_black(image):
    """Прозрачность — по яркости; цвет становится в полную силу, чтобы края не темнели."""
    image = image.convertToFormat(QImage.Format.Format_RGBA8888)
    bits = image.bits()
    bits.setsize(image.sizeInBytes())
    pixels = np.frombuffer(bits, "u1").reshape(image.height(), image.bytesPerLine())[:, :image.width() * 4].reshape(image.height(), -1, 4)
    bright = pixels[..., :3].max(-1)
    pixels[..., :3] = np.minimum(255, pixels[..., :3].astype(float) * 255 / np.maximum(bright, 1)[..., None]).astype("u1")
    pixels[..., 3] = bright
    return image


class Look:
    """Материал частиц: картинка, цвет, как накладывается. Картинка копируется в проект."""

    def __init__(self, library, project, lost):
        self.library = library
        self.project = Path(project)
        self.lost = lost
        self.known = {}

    def of(self, renderer):
        materials = renderer.get("m_Materials")
        guid = link(materials[0])[1] if isinstance(materials, list) and materials else ""
        if guid not in self.known:
            self.known[guid] = self._read(guid)
        return self.known[guid]

    def _read(self, guid):
        usual = {"Texture": "", "Additive": False, "Tint": (1.0, 1.0, 1.0, 1.0)}
        path = self.library.find(guid) if self.library and guid else None
        if path is None:
            return usual
        try:
            _kind, raw = next(iter(documents(path.read_text(encoding="utf-8", errors="replace"), ("21",)).values()))
        except (OSError, StopIteration):
            return usual
        props = raw.get("m_SavedProperties")
        props = props if isinstance(props, dict) else {}

        def table(name):
            return {k: v for item in props.get(name) or () if isinstance(item, dict) for k, v in item.items()}
        pictures = table("m_TexEnvs")
        floats = table("m_Floats")
        tints = table("m_Colors")
        texture = next((g for n in ("_BaseMap", "_MainTex", "_MainTexture", "_BaseColorMap", "_Texture", *pictures) if (g := link((pictures.get(n) or {}).get("m_Texture") if isinstance(pictures.get(n), dict) else None)[1])), "")
        tint = next((vector(tints[n], "rgba", 1.0) for n in ("_BaseColor", "_TintColor", "_Color") if n in tints), usual["Tint"])
        source = self.library.find(texture) if texture else None
        solid = source is not None and not self._has_alpha(source)
        if "_DstBlend" in floats or "_Blend" in floats:
            add = number(floats.get("_DstBlend"), 10) == 1 or number(floats.get("_Blend")) == 2
        else:
            add = solid or "add" in path.stem.lower()           # что за шейдер, не знаем: картинка на чёрном — значит, светится
        return {"Texture": self._bring(source, cut=solid and not add), "Additive": add, "Tint": (*(tint[:3] if max(tint[:3]) > 1 else map(particles.linear, tint[:3])), tint[3])}

    @staticmethod
    def _has_alpha(path):
        image = QImage(str(path))
        if image.isNull() or not image.hasAlphaChannel():
            return image.isNull()
        small = image.scaled(16, 16)
        return any(small.pixelColor(x, y).alpha() < 250 for x in range(16) for y in range(16))

    def _bring(self, path, cut):
        """Копия картинки в проекте. cut — чёрное сделать прозрачным: такие картинки Unity вырезала шейдером."""
        if path is None:
            return ""
        home = self.project / "Textures" / "Particles"
        plain = path.suffix.lower() in PLAIN and not cut
        target = home / (path.name if plain else path.stem + (" cut.png" if cut else ".png"))
        try:
            home.mkdir(parents=True, exist_ok=True)
            if not target.exists():
                if plain:
                    shutil.copy2(path, target)
                elif not (cut_black(QImage(str(path))) if cut else QImage(str(path))).save(str(target)):
                    self.lost.add(path.name)
                    return ""
        except OSError:
            self.lost.add(path.name)
            return ""
        return target.relative_to(self.project).as_posix()


class Converter:
    def __init__(self, path, project):
        self.path = Path(path)
        self.lost = set()
        self.records = documents(self.path.read_text(encoding="utf-8", errors="replace"))
        self.look = Look(Library.around(path), project, self.lost)
        self.items = {}
        self.ids = {}
        self.systems = {}

    def _of(self, kind):
        return {i: raw for i, (k, raw) in self.records.items() if k == kind and isinstance(raw, dict)}

    def run(self):
        """(наш префаб, что потеряно). ValueError — частиц в файле нет."""
        objects = self._of(OBJECT)
        places = {**self._of(PLACE), **self._of(RECT)}
        owner = {i: link(raw.get("m_GameObject"))[0] for i, raw in places.items()}
        systems = {link(raw.get("m_GameObject"))[0]: (i, raw) for i, raw in self._of(SYSTEM).items()}
        renderers = {link(raw.get("m_GameObject"))[0]: raw for raw in self._of(RENDERER).values()}
        if not systems:
            raise ValueError("no particles in this prefab")
        self.ids = {o: new_id() for o in objects}
        for order, (i, raw) in enumerate(places.items()):
            own = owner[i]
            if own in objects:
                self._object(own, objects[own], raw, owner.get(link(raw.get("m_Father"))[0]), order)
        for own, (number_, raw) in systems.items():
            if own in self.ids and self.ids[own] in self.items:
                self._system(own, number_, raw, renderers.get(own, {}))
        self._link_children(systems)
        root = self._one_root()
        self.items[root]["components"]["Transform"]["Position"] = [0.0, 0.0, 0.0]          # где префаб лежал в сцене Unity, неважно
        return {"root": root, "items": self.items}, self.lost

    def _object(self, own, raw, place, parent, order):
        x, y, z = vector(place.get("m_LocalPosition"))
        q = vector(place.get("m_LocalRotation"), "xyzw")
        rotation = turn(*q) if any(q) else QQuaternion()
        self.items[self.ids[own]] = {
            "name": str(raw.get("m_Name") or "Object"), "parent": self.ids.get(parent), "active": number(raw.get("m_IsActive"), 1) > .5, "folder": False, "order": order,
            "components": {"Transform": {"Position": [x, y, -z], "Rotation": tf.euler(rotation), "Scale": vector(place.get("m_LocalScale"), default=1.0)}}}

    def _system(self, own, number_, raw, renderer):
        item = self.items[self.ids[own]]
        values, (place, angles) = particles.convert(raw, renderer, self.look.of(renderer), self.lost)
        values = schema.fill(values, schema.COMPONENTS["ParticleSystem"])
        values["StartSize"] *= self._scale(self.ids[own], whole=number(raw.get("scalingMode")) == 0)
        aim = euler_turn(*angles) * (QQuaternion() if values["Shape"] in ("Sphere", "Box") else JET)
        self.systems[number_] = self.ids[own]
        if not any(i["parent"] == self.ids[own] for i in self.items.values()):
            t = item["components"]["Transform"]         # детей нет: поворачиваем сам объект
            now = QQuaternion.fromEulerAngles(*t["Rotation"])
            t["Rotation"] = tf.euler(now * aim)
            t["Position"] = [a + b for a, b in zip(t["Position"], tf.numbers(now.rotatedVector(QVector3D(place[0], place[1], -place[2]))))]
            item["components"]["ParticleSystem"] = values
            return
        child = self.systems[number_] = new_id()        # детей повернуть нельзя: источник — отдельным объектом
        self.items[child] = {"name": "Particles", "parent": self.ids[own], "active": True, "folder": False, "order": -1,
                             "components": {"Transform": {"Position": [place[0], place[1], -place[2]], "Rotation": tf.euler(aim), "Scale": [1.0, 1.0, 1.0]}, "ParticleSystem": values}}

    def _scale(self, item, whole):
        """Во сколько раз Unity увеличивала частицы: размер самого объекта или вместе с родителями."""
        scale = 1.0
        depth = 0
        while item in self.items and depth < 64:
            scale *= max(abs(n) for n in self.items[item]["components"]["Transform"]["Scale"])
            item, depth = (self.items[item]["parent"] if whole else None), depth + 1
        return scale

    def _link_children(self, systems):
        for number_, raw in systems.values():
            found = next((self.systems[n] for n in particles.children_on_death(raw) if n in self.systems), None)
            if found and number_ in self.systems:
                self.items[self.systems[number_]]["components"]["ParticleSystem"]["OnDeath"] = found

    def _one_root(self):
        """У префаба один корень; потерянные родители — тоже корни."""
        for item in self.items.values():
            if item["parent"] not in self.items:
                item["parent"] = None
        roots = [i for i, item in self.items.items() if item["parent"] is None]
        if len(roots) == 1:
            return roots[0]
        top = new_id()
        for i in roots:
            self.items[i]["parent"] = top
        self.items[top] = {"name": self.path.stem, "parent": None, "active": True, "folder": False, "order": 0, "components": {"Transform": schema.defaults(schema.COMPONENTS["Transform"])}}
        return top


def has_particles(path):
    """Есть ли в префабе система частиц (её переводит Converter); нет — это модель, её переводит сцена (app/unity.py)."""
    try:
        return bool(documents(Path(path).read_text(encoding="utf-8", errors="replace"), kinds=(SYSTEM,)))
    except OSError:
        return False


def convert(path, project):
    """(содержимое .pgprefab, что потеряно)."""
    return Converter(path, project).run()

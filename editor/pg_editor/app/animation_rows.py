"""Что показывает окно «Анимация» (оно на C#): дорожки с ключами, дерево «что можно двигать», кривая выбранной дорожки
и поле значения. Собирается из открытого клипа и выделенного объекта; состояние — в app/animation_link.py."""
from ..core import schema
from ..core.anim import anim_clip, anim_fields
from ..core.schema import Field
from ..kit import tr
from ..widgets import icons

SIMPLE = ("Turn", "Field", "Shape", "Event", *anim_clip.OBJECT)      # у этих в названии строки — только цель
OPEN = ("anim.object", "anim.fields", "anim.unity_bones")     # группы дерева, раскрытые сразу
PARTS = {"Turn": ("Place",), "BoneRotation": ("BonePosition", "BoneScale")}       # внутри кости — другие её дорожки
BUTTONS = ("plus", "to_start", "play", "pause", "key", "flag")
VECTOR = Field("value", "vec3", [0, 0, 0])
NUMBER = Field("value", "float", 0, min=0, max=1)


def row_title(track):
    """Подпись строки ключей: «Head», а у сдвига и поз из .anim — «Head · Сдвиг»."""
    target = track["target"] or track["kind"]
    if track["kind"] == "Event":
        return f"⚑ {target}"
    return target if track["kind"] in SIMPLE else f"{target.rsplit('/', 1)[-1]} · {tr('anim.kind_' + track['kind'])}"


def field_title(target):
    return " · ".join(schema.label(part) for part in target.split("."))


class AnimRows:
    def __init__(self, link):
        self.link = link

    @property
    def doc(self):
        return self.link.doc

    def state(self):
        link = self.link
        own = link.own
        rows = [{"title": row_title(track), "keys": [key[0] for key in track["keys"]]} for track in own["tracks"]] if own else [{"title": name, "keys": []} for name in link.imported]
        target = link.target
        track = anim_clip.find(own, *target) if own and target and target[0] != "Event" else None
        return {"clip": link.clip, "item": link.item or "", "own": bool(own), "convertible": link.clip.lower().endswith(".anim"),
                "length": link.length, "loop": bool(own and own["loop"]), "smooth": bool(own["smooth"]) if own else True,
                "time": link.time, "playing": link.playing, "target": list(target) if target else None,
                "rows": rows, "groups": self.groups(), "keys": track["keys"] if track else [], "value": self.value(),
                "icons": {name: icons.file(name) for name in BUTTONS}}

    def groups(self):
        """Дерево слева: [{key, title, open, items: [{kind, target, title, tip, parts}]}]. Пусто — двигать нечего."""
        link = self.link
        own = link.own
        if not (own and link.item):
            return []
        fields = [name for name, _f in anim_fields.of(self.doc, link.project, link.item)]
        children = anim_fields.children(self.doc, link.item)
        unity = sorted({track["target"] for track in own["tracks"] if track["kind"] in anim_clip.UNITY_BONES})
        moving = [(property_name, "") for property_name in anim_clip.OBJECT] + [(property_name, path) for path in children for property_name in anim_clip.OBJECT]
        groups = (("anim.object", moving), ("anim.fields", [("Field", field) for field in fields]), ("anim.bones", [("Turn", joint) for joint in link.joints]),
                  ("anim.unity_bones", [("BoneRotation", bone_path) for bone_path in unity]), ("anim.face", [("Shape", shape) for shape in link.shapes]))
        return [{"key": key, "title": str(tr(key)), "open": key in OPEN, "items": [self._item(kind, target) for kind, target in targets]}
                for key, targets in groups if targets]

    @staticmethod
    def _item(kind, target):
        if kind == "Field":
            title = field_title(target)
        elif kind == "BoneRotation":
            title = target.rsplit("/", 1)[-1]
        elif kind in anim_clip.OBJECT and target:
            title = f"{target} · {kind}"
        else:
            title = target or kind
        parts = [{"kind": part, "title": str(tr(f"anim.kind_{part}"))} for part in PARTS.get(kind, ())]
        return {"kind": kind, "target": target, "title": title, "tip": target if kind == "BoneRotation" else "", "parts": parts}

    def field(self):
        """Поле объекта, которое двигает выбранная дорожка «Field», или None."""
        link = self.link
        return next((found_field for name, found_field in anim_fields.of(self.doc, link.project, link.item) if name == link.target[1]), None)

    def value(self):
        """Под деревом: подсказка ({"note"}) или поле значения выбранной дорожки ({"field", "value", …})."""
        link = self.link
        own = link.own
        target = link.target
        if not (own and target):
            unity = link.clip.lower().endswith(".anim")
            key = "anim.no_object" if not link.item else "anim.no_clip" if not link.clip else ("anim.read_only_unity" if unity else "anim.read_only") if not own else "anim.choose"
            return {"note": str(tr(key))}
        if target[0] == "Event":
            return {"note": str(tr("anim.event_hint"))}
        value = anim_clip.sample(own, *target, link.time) if anim_clip.find(own, *target) else link.current()
        if target[0] != "Field":
            return self._shown(NUMBER if target[0] == "Shape" else VECTOR, value, link.item, "", "")
        field = self.field()
        if not (field and value is not None):
            return {"note": str(tr("anim.no_field"))}
        path, _slash, name = target[1].rpartition("/")
        component, _dot, _field = name.rpartition(".")
        owner = anim_fields.child_id(self.doc, link.item, path) or link.item
        return self._shown(field, anim_fields.from_key(field, value), owner, component, field.name)

    @staticmethod
    def _shown(field, value, owner, component, name):
        described = schema.plain({"x": [field]})["x"][0]
        return {"field": described, "value": value, "owner": owner or "", "component": component, "name": name}

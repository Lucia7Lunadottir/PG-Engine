"""Файл .pgtimeline для окна Timeline: дорожки, клипы, ключи, сигналы, отмена правок.
Формат — docs/TIMELINE.md; играет его движок (engine/src/PG.Core/Timeline и engine/src/PG.EditorHost/Timeline)."""
import copy
import json
import uuid

from .. import asset_kinds
from ..schema import Field

EASES = ("Linear", "InSine", "OutSine", "InOutSine", "InQuad", "OutQuad", "InOutQuad", "InCubic", "OutCubic", "InOutCubic",
         "InQuart", "OutQuart", "InOutQuart", "InExpo", "OutExpo", "InOutExpo", "InBack", "OutBack", "InOutBack",
         "InElastic", "OutElastic", "InOutElastic", "InBounce", "OutBounce", "InOutBounce", "Step")
KINDS = ("Animation", "Audio", "Text", "Tween", "Property", "Particles", "Vfx", "Activation", "Signal", "Timeline")
COLORS = {"Animation": "#45b8ac", "Audio": "#e8925a", "Text": "#e6e0d0", "Tween": "#7fb0f0", "Property": "#c99be8",
          "Particles": "#f0b45a", "Vfx": "#f07ab4", "Activation": "#8bd5ca", "Signal": "#ffd166", "Timeline": "#a6da95"}
NEEDS = {"Particles": ("ParticleSystem",), "Vfx": ("VisualEffect",)}         # какие компоненты нужны объекту дорожки
SPOTS = {"Property": "keys", "Signal": "signals"}                           # где лежат её точки; у остальных — clips

# кривые перехода: Auto — плавная движка, остальные — по имени (значения — data/generated/blend_curves.json, пишет сборка движка)
CURVES = ("Auto", *EASES)
_BLEND = (Field("blendIn", "float", 0.0, 0, 60), Field("blendInCurve", "enum", "Auto", options=CURVES),
          Field("blendOut", "float", 0.0, 0, 60), Field("blendOutCurve", "enum", "Auto", options=CURVES))
# поля клипа в «Свойствах», по виду дорожки (Field: имя, вид, по умолчанию, min, max)
CLIP_FIELDS = {
    "Animation": (
        Field("clip", "clip", ""),
        Field("offset", "float", 0.0, 0, 1e4),
        Field("speed", "float", 1.0, -10, 10),
        Field("loop", "bool", True),
        *_BLEND,
    ),
    "Audio": (
        Field("sound", "sound", "", options=("wav", "mp3", "ogg", "flac")),
        Field("volume", "float", 1.0, 0, 4),
        Field("offset", "float", 0.0, 0, 1e4),
        Field("group", "audio_group", "Effects"),
        Field("spatial", "bool", False),
        *_BLEND,
    ),
    "Text": (
        Field("speaker", "str", ""),
        Field("text", "str", ""),
        *_BLEND,
    ),
    "Tween": (
        Field("ease", "enum", "InOutQuad", options=EASES),
        Field("move", "bool", True),
        Field("position", "vec3", [0.0, 1.0, 0.0], when={"move": [True]}),
        Field("turn", "bool", False),
        Field("rotation", "vec3", [0.0, 0.0, 0.0], when={"turn": [True]}),
        Field("resize", "bool", False),
        Field("scale", "vec3", [1.0, 1.0, 1.0], when={"resize": [True]}),
        Field("relative", "bool", False),
        Field("toObject", "entity", ""),
    ),
    "Particles": (Field("burst", "int", 0, 0, 100000),),
    "Vfx": (Field("event", "str", ""),),
    "Activation": (),
    # вложенный Timeline: файл (ассет Timeline) или пусто — тогда тот, что стоит в Director объекта дорожки
    "Timeline": (
        Field("timeline", **asset_kinds.field("asset:Timeline"), tip="tip.timeline_nested"),
        Field("offset", "float", 0.0, 0, 1e4),
    ),
}
TIMES = (Field("start", "float", 0.0, 0, 1e5), Field("length", "float", 2.0, .01, 1e5))
KEY_FIELDS = (Field("time", "float", 0.0, 0, 1e5), Field("value", "vec3", [0.0, 0.0, 0.0]), Field("ease", "enum", "Smooth", options=("Smooth", *EASES)))
SIGNAL_FIELDS = (Field("time", "float", 0.0, 0, 1e5), Field("target", "entity", ""), Field("method", "str", ""), Field("argument", "str", ""))
_TWEEN = {"move": "position", "turn": "rotation", "resize": "scale"}


# свои поля дорожки (кроме имени, объекта и «выключена»)
TRACK_EXTRA = {
    "Text": (Field("element", "str", ""),),
    "Property": (Field("field", "str", "Light.Intensity"),),
    # Override — поверх другой анимации, как Override Track в Unity (её 12.12): кости маски и всё, что ниже них
    "Animation": (
        Field("override", "bool", False, tip="tip.timeline_override"),
        Field("mask", "bones", "", when={"override": [True]}, tip="tip.timeline_mask"),
        Field("weight", "float", 1.0, 0, 1, slider=True, when={"override": [True]}),
    ),
}


def track_fields(kind):
    """Поля дорожки в «Свойствах»: имя, объект (у сигналов его нет), свои поля вида, «выключена»."""
    target = () if kind == "Signal" else (Field("target", "entity", "", options=NEEDS.get(kind, ())),)
    return (Field("name", "str", kind), *target, *TRACK_EXTRA.get(kind, ()), Field("muted", "bool", False))


def item_fields(kind):
    """Поля точки дорожки: ключа (Property), сигнала (Signal) или клипа — начало, длина и поля вида."""
    return {"Property": KEY_FIELDS, "Signal": SIGNAL_FIELDS}.get(kind) or (*TIMES, *CLIP_FIELDS.get(kind, ()))


def get(item, name):
    """Поле точки так, как его показывают «Свойства». У Tween «куда» лежит внутри to."""
    if name in _TWEEN:
        return _TWEEN[name] in item.get("to", {})
    if name in _TWEEN.values():
        return item.get("to", {}).get(name, next(f.default for f in CLIP_FIELDS["Tween"] if f.name == name))
    return item.get(name)


def put(item, name, value):
    """Записать поле точки так, как его правят «Свойства». У Tween галочки move/turn/resize добавляют или убирают «куда»."""
    if name in _TWEEN:
        to = item.setdefault("to", {})
        if value:
            to[_TWEEN[name]] = next(f.default for f in CLIP_FIELDS["Tween"] if f.name == _TWEEN[name])
        else:
            to.pop(_TWEEN[name], None)
    elif name in _TWEEN.values():
        item.setdefault("to", {})[name] = value
    elif name == "toObject" and not value:
        item.pop(name, None)
    else:
        item[name] = value


class TimelineModel:
    """
    Открытый .pgtimeline. Отмена у Timeline своя (past/future — снимки целиком), не через Document:
    файл живёт отдельно от сцены. Каждая правка сначала зовёт remember().
    """

    def __init__(self, data=None):
        self.data = data if isinstance(data, dict) else {"format": 1, "length": 10.0, "tracks": []}
        self.data.setdefault("tracks", [])
        self.past = []
        self.future = []

    @classmethod
    def read(cls, path):
        """Прочитать файл; не читается или испорчен — пустой Timeline."""
        try:
            return cls(json.loads(path.read_text(encoding="utf-8")))
        except (OSError, ValueError):
            return cls()

    def write(self, path):
        """Записать в файл."""
        path.write_text(json.dumps(self.data, ensure_ascii=False, indent=1), encoding="utf-8")

    # --- отмена ----------------------------------------------------------------------------------
    def remember(self):
        """Запомнить, как было, перед правкой (не больше 200 шагов). Повторы после новой правки забываются."""
        self.past.append(copy.deepcopy(self.data))
        self.past = self.past[-200:]
        self.future.clear()

    def undo(self):
        """Ctrl+Z: вернуть прошлый снимок."""
        if self.past:
            self.future.append(self.data)
            self.data = self.past.pop()

    def redo(self):
        """Ctrl+Shift+Z: снова сделать отменённое."""
        if self.future:
            self.past.append(self.data)
            self.data = self.future.pop()

    # --- что внутри ------------------------------------------------------------------------------
    @property
    def tracks(self):
        """Список дорожек (меняется на месте — только после remember())."""
        return self.data["tracks"]

    @property
    def length(self):
        """Длина Timeline: заданная, но не короче последнего клипа и не меньше полсекунды."""
        return max(.5, float(self.data.get("length") or 0), self.end())

    def end(self):
        """Где кончается последний клип, ключ или сигнал."""
        ends = [i.get("start", 0) + i.get("length", 0) for t in self.tracks for i in t.get("clips", [])]
        ends += [p.get("time", 0) for t in self.tracks for key in ("keys", "signals") for p in t.get(key, [])]
        return max(ends, default=0)

    @staticmethod
    def spots(track):
        """Точки дорожки: клипы, ключи (Property) или сигналы (Signal) — список, который можно менять."""
        return track.setdefault(SPOTS.get(track["type"], "clips"), [])

    # --- правки (каждая — один шаг отмены) --------------------------------------------------------
    def add_track(self, kind, target=""):
        """Новая дорожка вида kind (для объекта target). Возвращает её номер."""
        self.remember()
        track = {"id": uuid.uuid4().hex[:8], "type": kind, "name": kind}
        if target and kind != "Signal":
            track["target"] = target
        if kind == "Property":
            track["field"] = "Light.Intensity"
        self.tracks.append(track)
        return len(self.tracks) - 1

    def add_item(self, track_index, time):
        """Клип, ключ или сигнал в эту секунду. Возвращает его номер."""
        self.remember()
        track = self.tracks[track_index]
        if track["type"] == "Property":
            item = {"time": round(time, 3), "value": [0.0, 0.0, 0.0], "ease": "Smooth"}
        elif track["type"] == "Signal":
            item = {"time": round(time, 3), "method": "", "argument": ""}
        else:
            item = {"start": round(time, 3), "length": 2.0}
            for f in CLIP_FIELDS.get(track["type"], ()):
                if f.name not in _TWEEN and f.name not in _TWEEN.values() and f.name != "toObject":
                    item[f.name] = copy.deepcopy(f.default)
            if track["type"] == "Tween":
                item["to"] = {"position": [0.0, 1.0, 0.0]}
        spots = self.spots(track)
        spots.append(item)
        return len(spots) - 1

    def remove(self, track_index, item_index=-1):
        """Удалить точку дорожки или, без item_index, всю дорожку."""
        self.remember()
        if item_index < 0:
            del self.tracks[track_index]
        else:
            del self.spots(self.tracks[track_index])[item_index]

    def set_track(self, track_index, name, value):
        """Поле дорожки из «Свойств». Пустой объект — убрать ключ target совсем."""
        self.remember()
        track = self.tracks[track_index]
        if name == "target" and not value:
            track.pop("target", None)
        else:
            track[name] = value

    def set_item(self, track_index, item_index, name, value):
        """Поле клипа, ключа или сигнала из «Свойств»."""
        self.remember()
        put(self.spots(self.tracks[track_index])[item_index], name, value)

    def place(self, track_index, item_index, start=None, length=None):
        """Сдвинуть или растянуть. Шаг отмены запоминают раньше (remember), пока тянут — нет."""
        item = self.spots(self.tracks[track_index])[item_index]
        key = "time" if "time" in item else "start"
        if start is not None:
            item[key] = round(max(0.0, start), 3)
        if length is not None and key == "start":
            item["length"] = round(max(.05, length), 3)

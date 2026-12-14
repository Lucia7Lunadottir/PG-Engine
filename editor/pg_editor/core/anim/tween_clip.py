"""Файл .pgtimeline для ручек конца Tween в «Сцене» (scene/tween_end.py). Само окно Timeline — на C#
(engine/src/PG.Editor/Timeline); окно сцены пока на Python, поэтому ручки читают и пишут файл здесь,
а окно Timeline подхватывает перемену и оставляет прежнее шагом отмены."""
import json
from pathlib import Path

PARTS = {"move": "position", "turn": "rotation", "resize": "scale"}        # галочка клипа Tween -> что лежит в его to
USUAL = {"position": [0.0, 1.0, 0.0], "rotation": [0.0, 0.0, 0.0], "scale": [1.0, 1.0, 1.0]}


def put(clip, name, value):
    """Записать поле клипа Tween так, как его правят «Свойства»: «куда» лежит внутри to, галочки добавляют или убирают его часть."""
    to = clip.setdefault("to", {})
    if name in PARTS:
        if value:
            to.setdefault(PARTS[name], list(USUAL[PARTS[name]]))
        else:
            to.pop(PARTS[name], None)
    elif name in USUAL:
        to[name] = value
    else:
        clip[name] = value


class TimelineFile:
    """Открытый .pgtimeline: дорожки и клипы — ровно столько, сколько нужно ручкам. Отмену ведёт окно Timeline."""

    def __init__(self, path):
        self.path = Path(path)
        try:
            self.data = json.loads(self.path.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            self.data = {"format": 1, "tracks": []}
        self.data.setdefault("tracks", [])

    @property
    def tracks(self):
        return self.data["tracks"]

    @staticmethod
    def spots(track):
        return track.setdefault("clips", [])

    def remember(self):
        """Шаг отмены запоминает окно Timeline, когда видит, что файл поменялся."""

    def write(self):
        """Записать целиком и сразу (сначала рядом, потом подменой): окно Timeline не прочитает файл наполовину записанным."""
        draft = self.path.with_name(self.path.name + ".saving")
        draft.write_text(json.dumps(self.data, ensure_ascii=False, indent=1), encoding="utf-8")
        draft.replace(self.path)

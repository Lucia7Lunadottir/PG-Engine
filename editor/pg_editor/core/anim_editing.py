"""Правка открытого клипа через документ: у каждой своя отмена."""
from . import anim_clip as ac


class ClipEditing:
    def __init__(self, doc):
        self.doc, self.key = doc, ""

    @property
    def clip(self):
        """Клип, который можно править, или None."""
        return self.doc.data["clips"].get(self.key)

    def _write(self, clip, merge=None):
        self.doc.edit("anim.edit", "clips", {self.key: clip}, merge=merge)

    def change(self, values):
        if self.clip:
            self._write({**self.clip, **values}, ("anim", *values))

    def set_value(self, target, time, value):
        """Покрутили число — в этом месте времени появился или изменился ключ."""
        if self.clip and target:
            self._write(ac.set_key(self.clip, *target, time, value), ("key", target, round(time, 3)))

    def add_key(self, target, time, place):
        """Запомнить выбранную кость или то, как объект стоит сейчас в сцене (place — его Transform)."""
        clip = self.clip
        if target and target[0] not in ac.OBJECT:
            return self._write(ac.set_key(clip, *target, time, ac.sample(clip, *target, time)))
        for kind in ac.OBJECT:
            clip = ac.set_key(clip, kind, "", time, list(place[kind]))
        self._write(clip)

    def _track(self, row):
        tracks = self.clip["tracks"] if self.clip else ()
        return (tracks[row]["kind"], tracks[row]["target"]) if row < len(tracks) else None

    def target_of(self, row):
        return self._track(row)

    def move_key(self, row, old, new):
        if target := self._track(row):
            self._write(ac.move_key(self.clip, *target, old, new))

    def remove_key(self, row, time):
        if target := self._track(row):
            self._write(ac.remove_key(self.clip, *target, time))

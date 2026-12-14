"""Правка открытого клипа через документ: у каждой своя отмена."""
from . import anim_clip as ac


class ClipEditing:
    def __init__(self, doc):
        self.doc = doc
        self.key = ""

    @property
    def clip(self):
        """Клип, который можно править, или None."""
        return self.doc.data["clips"].get(self.key)

    def _write(self, clip, merge=None):
        self.doc.edit("anim.edit", "clips", {self.key: clip}, merge=merge)

    def change(self, values):
        if self.clip:
            self._write({**self.clip, **values}, ("anim", *values))

    def set_value(self, target, time, value, merge=None):
        """Покрутили число — в этом месте времени появился или изменился ключ. merge — правки с тем же знаком склеиваются
        в одну отмену; по умолчанию — все правки этого ключа подряд, у гизмо кости — одно перетаскивание."""
        if self.clip and target:
            self._write(ac.set_key(self.clip, *target, time, value), merge or ("key", target, round(time, 3)))

    def set_values(self, values, time, merge):
        """Несколько ключей разом — одна правка (Auto IK поворачивает всю цепочку). values — [(цель, значение)]."""
        clip = self.clip
        if clip and values:
            for target, value in values:
                clip = ac.set_key(clip, *target, time, value)
            self._write(clip, merge)

    def add_key(self, target, time, place):
        """Запомнить выбранную кость или то, как объект стоит сейчас в сцене (place — его Transform)."""
        clip = self.clip
        if target and target[0] not in ac.OBJECT:
            return self._write(ac.set_key(clip, *target, time, ac.sample(clip, *target, time)))
        path = target[1] if target else ""                   # ребёнок в клипе родителя: его путь
        for kind in ac.OBJECT:
            clip = ac.set_key(clip, kind, path, time, list(place[kind]))
        self._write(clip)

    # --- кривые ---------------------------------------------------------------------------
    def keys(self, target):
        track = ac.find(self.clip, *target) if self.clip and target else None
        return track["keys"] if track else []

    def set_mode(self, target, time, mode, merge=None):
        self._write(ac.set_mode(self.clip, *target, time, mode), merge)

    def drag_key(self, target, old, new, value, merge):
        """Ключ тянут по кривой: меняются и время, и значение."""
        clip = ac.move_key(self.clip, *target, old, new)
        self._write(ac.set_key(clip, *target, new, value), merge)

    def drop_key(self, target, time):
        self._write(ac.remove_key(self.clip, *target, time))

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

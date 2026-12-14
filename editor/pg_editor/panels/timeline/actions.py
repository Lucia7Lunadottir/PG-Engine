"""Что окно Timeline делает с дорожками и клипами по кнопкам, меню и клавишам: добавить, удалить, дублировать, разрезать,
выключить, закрыть на замок, переставить. Каждое действие — один шаг отмены; после него файл записан и лента перерисована."""
from ...core.anim import timeline_ops as ops


class TimelineActions:
    def __init__(self, panel):
        self.panel = panel

    def _done(self, chosen):
        """Действие сделано: что теперь выбрано — и записать, показать."""
        self.panel.chosen = self.panel.view.chosen = chosen
        self.panel.save()
        self.panel.changed()

    def _has(self, track, item=-1):
        """Есть такая дорожка (и точка на ней) — и она не под замком."""
        if not self.panel.model or not 0 <= track < len(self.panel.model.tracks) or self.panel.model.tracks[track].get("locked"):
            return False
        return item < 0 or item < len(self.panel.model.spots(self.panel.model.tracks[track]))

    def add_item(self, track, time):
        """Новый клип, ключ или сигнал на дорожке в эту секунду."""
        if self._has(track):
            self._done((track, self.panel.model.add_item(track, time)))

    def remove(self, track, item):
        """Удалить клип (или дорожку, если item = −1)."""
        if self.panel.model and 0 <= track < len(self.panel.model.tracks):
            self.panel.model.remove(track, item)
            self._done((-1, -1))

    def duplicate_item(self, track, item):
        if item >= 0 and self._has(track, item):
            self._done((track, ops.duplicate_item(self.panel.model, track, item)))

    def split_item(self, track, item):
        """Разрезать выбранный клип по бегунку (S)."""
        if item >= 0 and self._has(track, item) and (right := ops.split_item(self.panel.model, track, item, self.panel.time)) >= 0:
            self._done((track, right))

    def clear_blend(self, track, item):
        """Убрать у клипа свои blendIn и blendOut одним шагом отмены."""
        self.panel.model.remember()
        for name in ("blendIn", "blendOut"):
            self.panel.model.spots(self.panel.model.tracks[track])[item][name] = 0.0
        self._done((track, item))

    def toggle_flag(self, track, name):
        """Глаз (muted) или замок (locked) дорожки."""
        if self.panel.model and 0 <= track < len(self.panel.model.tracks):
            self.panel.model.set_track(track, name, not self.panel.model.tracks[track].get(name, False))
            self._done(self.panel.chosen)

    def add_override(self, track):
        self._done((ops.add_override(self.panel.model, track), -1))

    def duplicate_track(self, track):
        self._done((ops.duplicate_track(self.panel.model, track), -1))

    def move_track(self, track, step):
        self._done((ops.move_track(self.panel.model, track, step), -1))

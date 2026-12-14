"""Меню окна Timeline по правой кнопке: у клипа, у дорожки, у пустого места — и меню «＋» с видами дорожек.
Сами действия делает окно (TimelinePanel); здесь — только какие пункты когда показать."""
from PyQt6.QtWidgets import QMenu

from ...core.anim import timeline_ops as ops
from ...core.anim.timeline_model import KINDS
from ...kit import tr


class TimelineMenus:
    def __init__(self, panel):
        self.panel = panel

    def tracks(self, parent=None, title=""):
        """Меню «добавить дорожку»: все виды дорожек."""
        menu = QMenu(title, parent or self.panel)
        for kind in KINDS:
            menu.addAction(str(tr(f"timeline.track_{kind.lower()}")), lambda k=kind: self.panel.add_track(k))
        return menu

    def build(self, row, item, time):
        """Меню для того, что под мышью: клип (row и item), дорожка (item = −1) или пустое место (row = −1)."""
        model = self.panel.model
        if model is None:
            return None
        if row < 0:
            return self.tracks()
        menu = QMenu(self.panel)
        track = model.tracks[row]
        locked = bool(track.get("locked"))
        if item >= 0:
            self._clip(menu, row, item, track, locked)
            menu.addSeparator()
        add = menu.addAction(str(tr("timeline.add_clip_here")), lambda: self.panel.actions.add_item(row, time))
        add.setEnabled(not locked)
        menu.addSeparator()
        self._track(menu, row, track)
        return menu

    def _clip(self, menu, row, item, track, locked):
        panel = self.panel
        clip = panel.model.spots(track)[item]
        actions = [menu.addAction(str(tr("timeline.duplicate")), lambda: panel.actions.duplicate_item(row, item))]
        if ops.is_clip_track(track):
            split = menu.addAction(str(tr("timeline.split")), lambda: panel.actions.split_item(row, item))
            split.setEnabled(ops.can_split(panel.model, row, item, panel.time))
            actions.append(split)
            if clip.get("blendIn") or clip.get("blendOut"):
                actions.append(menu.addAction(str(tr("timeline.clear_blend")), lambda: panel.actions.clear_blend(row, item)))
        actions.append(menu.addAction(str(tr("timeline.delete_clip")), lambda: panel.actions.remove(row, item)))
        for action in actions:
            action.setEnabled(action.isEnabled() and not locked)

    def _track(self, menu, row, track):
        panel = self.panel
        if track["type"] == "Animation" and not track.get("override"):
            menu.addAction(str(tr("timeline.add_override")), lambda: panel.actions.add_override(row))
        menu.addAction(str(tr("timeline.unmute" if track.get("muted") else "timeline.mute")), lambda: panel.actions.toggle_flag(row, "muted"))
        menu.addAction(str(tr("timeline.unlock" if track.get("locked") else "timeline.lock")), lambda: panel.actions.toggle_flag(row, "locked"))
        menu.addSeparator()
        menu.addAction(str(tr("timeline.duplicate_track")), lambda: panel.actions.duplicate_track(row))
        up = menu.addAction(str(tr("timeline.track_up")), lambda: panel.actions.move_track(row, -1))
        up.setEnabled(row > 0)
        down = menu.addAction(str(tr("timeline.track_down")), lambda: panel.actions.move_track(row, 1))
        down.setEnabled(row + 1 < len(panel.model.tracks))
        menu.addSeparator()
        menu.addMenu(self.tracks(menu, str(tr("timeline.add_track"))))
        menu.addAction(str(tr("timeline.delete_track")), lambda: panel.actions.remove(row, -1))

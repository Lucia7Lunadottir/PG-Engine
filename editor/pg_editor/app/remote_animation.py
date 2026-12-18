"""Команды пульта для окна «Анимация» (оно на C#: engine/src/PG.Editor/Animation/AnimationWindow.cs): что показать,
открыть клип, перемотать, поставить и подвинуть ключ, поправить кривую. Дела делают app/animation_link.py и документ —
поэтому всё отменяется Ctrl+Z."""
from ..core import field_choices
from ..core.anim import anim_clip
from .remote_base import RemoteError, command, edit


class AnimationCommands:
    @property
    def _anim(self):
        return self.window.animation

    def _own_target(self):
        """Выбранная дорожка клипа, который можно править; иначе — понятный отказ."""
        link = self._anim
        if not (link.own and link.target):
            raise RemoteError("no editable clip or no track chosen in the Animation window")
        return link.target

    @command
    def anim_state(self):
        """What the Animation window shows: the clip, its rows with key times, the tree of things to animate, the chosen track's keys, the value field, time."""
        return self._anim.state()

    @command
    def anim_value(self):
        """The chosen track's value at the time cursor, as the value field shows it (null — there is only a hint)."""
        return self._anim.rows.value().get("value")

    @command
    def anim_clips(self):
        """Clips of the project to choose from: [[value, title]]."""
        listed = field_choices.choices(self.doc, self.window.workspace.project, self._anim.item, "clip")
        return [list(pair) for pair in listed]

    @command
    def anim_open(self, clip):
        """Open a clip in the Animation window (empty — none)."""
        self._anim.open(str(clip or ""))

    @edit
    def anim_new(self):
        """Create a new clip and open it, like the plus button."""
        self._anim.new_wanted.emit()

    @edit
    def anim_convert(self):
        """Turn the open .anim into an own clip that can be edited (the Edit button)."""
        self._anim.convert_wanted.emit(self._anim.clip)

    @command
    def anim_seek(self, time):
        """Move the time cursor; the scene shows the pose at that moment. Returns whether the clip is still playing."""
        self._anim.seek(float(time))
        return {"time": self._anim.time, "playing": self._anim.playing}

    @command
    def anim_play(self, on):
        """Play or pause. Returns {time, playing}: playing needs a clip and a selected object."""
        self._anim.play(bool(on))
        return {"time": self._anim.time, "playing": self._anim.playing}

    @command
    def anim_pick(self, kind="", target="", row=-1):
        """Choose what to animate: a tree item (kind, target) or a row of the key sheet; nothing — clear the choice."""
        link = self._anim
        if int(row) >= 0:
            return link.pick(link.edit.target_of(int(row)))
        link.pick((str(kind), str(target)) if kind else None)

    @edit
    def anim_change(self, length=None, loop=None):
        """Change the clip's length or looping."""
        values = {}
        if length is not None:
            values["length"] = max(.05, float(length))
        if loop is not None:
            values["loop"] = bool(loop)
        self._anim.edit.change(values)

    @edit
    def anim_add_key(self):
        """Add a key at the time cursor (the key button)."""
        self._anim.add_key()

    @edit
    def anim_add_event(self, name):
        """Add a clip event at the time cursor: the engine calls OnAnimationEvent(name) then."""
        self._anim.add_event(str(name))

    @edit
    def anim_set(self, value):
        """Set the chosen track's value at the time cursor (a key appears or changes)."""
        self._anim.set_value(value)

    @edit
    def anim_move_key(self, row, old, new):
        """Move a key of a row in time."""
        self._anim.edit.move_key(int(row), float(old), float(new))
        self._anim.seek(float(new))

    @edit
    def anim_remove_key(self, row, time):
        """Remove a key of a row."""
        self._anim.edit.remove_key(int(row), float(time))

    # --- кривые выбранной дорожки -------------------------------------------------------------------
    @edit
    def anim_curve_add(self, time):
        """Add a key on the curve of the chosen track at this time, keeping the curve's value there."""
        target = self._own_target()
        link = self._anim
        link.edit.set_value(target, float(time), anim_clip.sample(link.own, *target, float(time)))

    @edit
    def anim_curve_drag(self, moves, merge):
        """Drag keys of the chosen track: moves — [[time now, new time, new value]], applied in order; merge — one undo for the whole gesture."""
        target = self._own_target()
        for old, new, value in moves:
            self._anim.edit.drag_key(target, float(old), float(new), value, ("curve", str(merge)))

    @edit
    def anim_curve_mode(self, times, mode, merge):
        """Set the curve mode of keys: "", auto, linear, step, or {in, out} slopes for free handles."""
        target = self._own_target()
        if not (isinstance(mode, dict) or mode in ("", *anim_clip.MODES)):
            raise RemoteError("mode is '', auto, linear, step or {in, out}")
        for time in times:
            self._anim.edit.set_mode(target, float(time), mode, ("mode", str(merge)))

    @edit
    def anim_curve_drop(self, times):
        """Remove keys of the chosen track."""
        target = self._own_target()
        for time in times:
            self._anim.edit.drop_key(target, float(time))

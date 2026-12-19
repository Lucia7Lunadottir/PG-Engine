"""Команды пульта для окна «Аниматор» (оно на C#: engine/src/PG.Editor/Animators/AnimatorWindow.cs).
Поле — общими командами графов с section="animator" (app/remote_graphs.py: graph_add, graph_move, graph_connect,
graph_select, graph_enter, graph_layer, graph_group…); здесь — то, что есть только у «Аниматора»: список контроллеров,
плашки уровня, стрелка по двум плашкам, начальное состояние, свойства справа, параметры, слои и маска.
Все правки идут через документ, с Ctrl+Z."""
from ..core import field_choices
from . import animator_shown
from .animator_edits import KINDS
from .remote_base import RemoteError, command, edit

TYPES = animator_shown.TYPES


class AnimatorCommands:
    @property
    def _animator(self):
        return self.window.animator

    def _records(self):
        """Узлы и провода открытого слоя; контроллер не открыт — отказ."""
        if not self._animator.is_open:
            raise RemoteError("no animator controller is open")
        return self._animator.records()

    def _box(self, key):
        """Состояние или группа открытого слоя."""
        records = self._records()
        if key not in records or records[key]["type"] not in ("State", "Group"):
            raise RemoteError(f"no state or group {key} in the shown layer")
        return key

    def _layer(self, layer):
        self._records()
        if layer not in self._animator.edits.layer_ids():
            raise RemoteError(f"no layer {layer}")
        return layer

    # --- что показано ---------------------------------------------------------------------------------
    @command
    def animator_state(self):
        """What the Animator window shows: controllers of the project, the open one, its layers and parameters, boxes and arrows of the open level, the chosen item."""
        return self._animator.panels()

    @command
    def animator_live(self):
        """What plays right now in the running game: progress bars of boxes, lit arrows, parameter values. version — of the shown controller."""
        return self._animator.live_state()

    @command
    def animator_open(self, key):
        """Open a controller of the project in the window ("" — none)."""
        self._animator.open_wanted.emit(str(key))

    @command
    def animator_new(self):
        """Create a new controller in Animations and open it; the selected object gets an Animator with it."""
        self._animator.new_wanted.emit()

    @command
    def animator_outside(self):
        """Where an arrow can lead from the open group to the outside: [[id, "Group / State"]]."""
        return animator_shown.outside(self._records(), self._animator.inside)

    @command
    def animator_clips(self):
        """Clips of the project for a state: [[value, title]]."""
        listed = field_choices.choices(self.doc, self.window.workspace.project, "", "clip")
        return [list(pair) for pair in listed]

    @command
    def animator_bones(self, layer):
        """Bones for the layer mask: {bones: [[bone, parent]] of the model that uses this controller, mask: the bones the layer moves or null — all}."""
        layer = self._layer(str(layer))
        bones = [[bone, parent] for bone, parent in self.window.animators.bones()]
        return {"bones": bones, "mask": self._animator.mask(layer)}

    # --- поле: то, чего нет в общих командах ----------------------------------------------------------
    @edit
    def animator_add_state(self, x, y, clip=""):
        """Add a state to the open level at a point of the field; with a clip — named after it. Returns its id."""
        self._records()
        return self._animator.edits.add_state(float(x), float(y), str(clip))

    @edit
    def animator_arrow(self, start, end):
        """Draw an arrow from box start to box end (end may be a state or group outside the open group). Returns the transition id, or "" when not allowed."""
        self._records()
        return self._animator.edits.arrow(str(start), str(end))

    @edit
    def animator_default(self, key):
        """Make a state or a group the first one of the open level."""
        self._animator.edits.set_default(self._box(key))

    @edit
    def animator_dissolve(self, key):
        """Dissolve a group: everything inside goes one level up."""
        records = self._records()
        if records.get(key, {}).get("type") != "Group":
            raise RemoteError(f"no group {key}")
        self._animator.edits.dissolve(key)

    # --- свойства выбранного --------------------------------------------------------------------------
    @edit
    def animator_set(self, kind, id, values, merge=""):
        """Change fields of a state (name, speed, speedParameter, tree, blend, blendY, motions, behaviours), a group (name, behaviours) or a transition (conditions, exitTime, duration, fixed, toSelf — only from Any State: may it re-enter the state that is playing). merge — one undo for a whole drag."""
        records = self._records()
        if kind not in KINDS:
            raise RemoteError("kind is state, group or transition")
        wanted = {"state": "State", "group": "Group", "transition": "link"}[kind]
        if records.get(id, {}).get("type") != wanted:
            raise RemoteError(f"no {kind} {id}")
        self._animator.edits.change(kind, id, dict(values), str(merge) or None)

    # --- параметры и слои -----------------------------------------------------------------------------
    @edit
    def animator_parameter(self, do, name="", value=None, merge=""):
        """Parameters of the controller. do: add (name — Float, Int, Bool or Trigger), rename (value — the new name), remove, default (value — a number)."""
        self._records()
        edits = self._animator.edits
        if do == "add" and name in TYPES:
            edits.add_parameter(name)
        elif do == "rename":
            edits.rename_parameter(str(name), str(value or ""))
        elif do == "remove":
            edits.remove_parameter(str(name))
        elif do == "default":
            edits.set_parameter(str(name), float(value or 0), str(merge) or None)
        else:
            raise RemoteError("do is add (name — a type), rename, remove or default")

    @edit
    def animator_layers(self, do, layer="", value=None, merge=""):
        """Layers of the controller (layer — its id; open one — graph_layer). do: add, remove (not the first one), weight (value 0…1), mask (value — a list of bones or null for all)."""
        records = self._records()
        edits = self._animator.edits
        if do == "add":
            return self._animator.add_layer()
        layer = self._layer(str(layer))
        if do == "remove":
            edits.remove_layer(layer)
        elif do == "weight" and layer != edits.layer_ids()[0]:
            edits.change_layer(layer, {"weight": float(value or 0)}, str(merge) or None)
        elif do == "mask":
            edits.change_layer(layer, {"mask": None if value is None else list(value)})
        elif do != "weight":
            raise RemoteError("do is add, remove, weight or mask")
        return ""

"""Команды пульта для окна «Аниматор» (оно на C#: engine/src/PG.Editor/Animator/AnimatorWindow.cs).
Все правки — открытого контроллера, показанного слоя и открытой группы; идут через документ, с Ctrl+Z."""
from ..core import field_choices
from ..core.anim import controller, controller_groups
from . import animator_shown
from .animator_edits import FIELDS
from .remote_base import RemoteError, command, edit


class AnimatorCommands:
    @property
    def _animator(self):
        return self.window.animator

    def _layer(self):
        """Показанный слой; контроллер не открыт — отказ."""
        layer = self._animator.layer_data
        if layer is None:
            raise RemoteError("no animator controller is open")
        return layer

    def _place(self, key):
        """Состояние или группа показанного слоя."""
        layer = self._layer()
        if key not in layer["states"] and key not in layer["groups"]:
            raise RemoteError(f"no state or group {key} in the shown layer")
        return key

    def _layer_number(self, number):
        self._layer()
        number = int(number)
        if not 0 <= number < len(self._animator.controller["layers"]):
            raise RemoteError(f"no layer {number}")
        return number

    # --- что показано ---------------------------------------------------------------------------------
    @command
    def animator_state(self):
        """What the Animator window shows: controllers of the project, the open one, its layers and parameters, boxes and arrows of the open group, the chosen item."""
        return self._animator.state()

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
    def animator_layer(self, number):
        """Show another layer."""
        self._animator.choose_layer(self._layer_number(number))

    @command
    def animator_enter(self, group):
        """Open a group of states: its id, "up" — go outside, "" — the layer itself."""
        layer = self._layer()
        if group not in ("", controller_groups.UP) and group not in layer["groups"]:
            raise RemoteError(f"no group {group}")
        self._animator.enter(str(group))

    @command
    def animator_pick(self, kind, ids):
        """Choose what the right side shows: kind — state, group or transition; ids — theirs (several transitions of one arrow)."""
        if kind not in ("", *FIELDS):
            raise RemoteError("kind is state, group, transition or empty")
        self._animator.pick(str(kind), [str(item_id) for item_id in ids])

    @command
    def animator_outside(self):
        """Where an arrow can lead from the open group to the outside: [[id, "Group / State"]]."""
        return animator_shown.outside(self._layer(), self._animator.group)

    @command
    def animator_clips(self):
        """Clips of the project for a state: [[value, title]]."""
        listed = field_choices.choices(self.doc, self.window.workspace.project, "", "clip")
        return [list(pair) for pair in listed]

    @command
    def animator_bones(self, layer):
        """Bones for the layer mask: {bones: [[bone, parent]] of the model that uses this controller, mask: the bones the layer moves or null — all}."""
        number = self._layer_number(layer)
        bones = [[bone, parent] for bone, parent in self.window.animators.bones()]
        return {"bones": bones, "mask": self._animator.controller["layers"][number]["mask"]}

    # --- поле графа -----------------------------------------------------------------------------------
    @edit
    def animator_move(self, places):
        """Boxes were dragged: {id: [x, y]}. One undo."""
        self._layer()
        self._animator.edits.move({str(key): (float(at[0]), float(at[1])) for key, at in places.items()})

    @edit
    def animator_add_state(self, x, y, clip=""):
        """Add a state to the open group at a point of the field; with a clip — named after it. Returns its id."""
        self._layer()
        return self._animator.edits.add_state(float(x), float(y), str(clip))

    @edit
    def animator_add_group(self, x, y):
        """Add a group of states (a sub-state machine) to the open group. Returns its id."""
        self._layer()
        return self._animator.edits.add_group(float(x), float(y))

    @edit
    def animator_connect(self, start, end):
        """Draw an arrow between boxes (ids, "entry:", "any", "exit"). Returns the transition id, or "" when such an arrow is not allowed."""
        self._layer()
        return self._animator.edits.connect(str(start), str(end))

    @edit
    def animator_default(self, key):
        """Make a state or a group the first one of the open group."""
        self._animator.edits.set_default(self._place(key))

    @edit
    def animator_gather(self, keys):
        """Put states and groups into a new group. Returns its id."""
        keys = [self._place(key) for key in keys]
        if not keys:
            raise RemoteError("nothing to gather")
        return self._animator.edits.gather(keys)

    @edit
    def animator_dissolve(self, key):
        """Dissolve a group: everything inside goes one level up."""
        if key not in self._layer()["groups"]:
            raise RemoteError(f"no group {key}")
        self._animator.edits.dissolve(key)

    @edit
    def animator_remove(self, keys=(), transitions=()):
        """Remove states, groups and transitions. One undo."""
        self._layer()
        self._animator.edits.remove([str(key) for key in keys], [str(transition) for transition in transitions])

    # --- свойства выбранного --------------------------------------------------------------------------
    @edit
    def animator_set(self, kind, id, values, merge=""):
        """Change fields of a state (name, speed, speedParameter, tree, blend, blendY, motions, behaviours), a group (name, behaviours) or a transition (conditions, exitTime, duration, fixed, toSelf — only from Any State: may it re-enter the state that is playing). merge — one undo for a whole drag."""
        layer = self._layer()
        if kind not in FIELDS:
            raise RemoteError("kind is state, group or transition")
        known = controller.find_transition(layer, id) if kind == "transition" else id in layer[f"{kind}s"]
        if not known:
            raise RemoteError(f"no {kind} {id}")
        self._animator.edits.change(kind, id, dict(values), str(merge) or None)

    # --- параметры и слои -----------------------------------------------------------------------------
    @edit
    def animator_parameter(self, do, name="", value=None, merge=""):
        """Parameters of the controller. do: add (name — Float, Int, Bool or Trigger), rename (value — the new name), remove, default (value — a number)."""
        self._layer()
        edits = self._animator.edits
        if do == "add" and name in controller.TYPES:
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
    def animator_layers(self, do, number=0, value=None, merge=""):
        """Layers of the controller. do: add, remove (not the first one), weight (value 0…1), mask (value — a list of bones or null for all)."""
        self._layer()
        edits = self._animator.edits
        if do == "add":
            return edits.add_layer()
        number = self._layer_number(number)
        if do == "remove":
            edits.remove_layer(number)
        elif do == "weight" and number > 0:
            edits.change_layer(number, {"weight": min(1.0, max(0.0, float(value or 0)))}, str(merge) or None)
        elif do == "mask":
            edits.change_layer(number, {"mask": None if value is None else sorted(str(bone) for bone in value)})
        elif do != "weight":
            raise RemoteError("do is add, remove, weight or mask")

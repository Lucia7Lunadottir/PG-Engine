"""Команды пульта для окна «Управление» (оно на C#: engine/src/PG.Editor/InputActions/InputWindow.cs)."""
from ..core.input import input_bindings
from .remote_base import RemoteError, command, edit

STACKS = ("interactions", "processors")


class InputBase:
    """Общее для команд окна «Управление»: связка окна и проверки «выбрано ли»."""
    @property
    def _input(self):
        return self.window.input

    def _action(self, action):
        if action not in self.doc.data["input"]:
            raise RemoteError(f"no action {action}")
        return action

    def _chosen(self):
        if self._input.current not in self.doc.data["input"]:
            raise RemoteError("no action is chosen")
        return self.doc.data["input"][self._input.current]

    def _binding(self):
        if self._input.bindings.chosen is None:
            raise RemoteError("no binding is chosen")
        return self._input.bindings.chosen


class InputCommands(InputBase):
    """Наборы, действия и что выбрано."""
    @command
    def input_state(self):
        """What the Input window shows: action maps, the actions of the open map with their bindings, what is chosen and its properties, gamepads."""
        return self._input.state()

    @command
    def input_devices(self):
        """All devices as a tree for choosing a control: device, group (with fits — whether it suits the chosen action), controls [path, title]."""
        return self._input.devices()

    @command
    def input_choose(self, action, binding=-1, part=""):
        """Choose an action, one of its bindings (by number) or a part of a composite binding (up, with…)."""
        self._action(action)
        number = int(binding)
        if number >= len(self.doc.data["input"][action]["bindings"]):
            raise RemoteError(f"no binding {number}")
        self._input.choose(action, number if number >= 0 else None, str(part) or None)

    @command
    def input_map(self, name):
        """Open an action map."""
        self._input.use_map(str(name))

    @command
    def input_listen(self, on=True):
        """Wait for a key, a mouse or gamepad button: it becomes the path of the chosen binding. Escape cancels."""
        self._input.listen(bool(on))

    @edit
    def input_add(self, map=""):
        """Add an action to the open map (or to the named one)."""
        self._input.add(str(map))

    @edit
    def input_add_map(self, name):
        """Add an action map: it appears with its first action. False — the name does not fit (it becomes a C# word)."""
        return self._input.add_map(str(name).strip())

    @edit
    def input_rename_map(self, old, new):
        """Rename an action map. False — the name does not fit."""
        return self._input.rename_map(str(old), str(new).strip())

    @edit
    def input_remove(self, action, binding=-1):
        """Remove an action or one of its bindings."""
        number = int(binding)
        if number >= len(self.doc.data["input"][self._action(action)]["bindings"]):
            raise RemoteError(f"no binding {number}")
        self._input.remove_at(action, number if number >= 0 else None)

    @edit
    def input_bind(self, action, kind=input_bindings.PLAIN):
        """Add a binding to an action: plain, axis (two buttons), vector (four buttons), mod1, mod2 (with modifiers)."""
        if kind not in input_bindings.NEW:
            raise RemoteError(f"no binding kind {kind}")
        self._input.bindings.add(self._action(action), kind)

    @edit
    def input_rename(self, name):
        """Rename the chosen action. False — the name does not fit (it becomes a C# word) or is taken."""
        self._chosen()
        return self._input.rename(str(name).strip())

    @edit
    def input_types(self, action_type, control_type):
        """Action Type (Value, Button, PassThrough) and Control Type of the chosen action."""
        self._chosen()
        if action_type not in input_bindings.ACTION_TYPES or input_bindings.CONTROL_TYPES.get(control_type) is None:
            raise RemoteError(f"no such types: {action_type}, {control_type}")
        self._input.set_types(action_type, control_type)

    @edit
    def input_initial(self, on):
        """Initial State Check of the chosen action."""
        self._chosen()
        self._input.edit(initial=True if on else None)


class InputBindingCommands(InputBase):
    """Выбранное назначение и списки Interactions и Processors."""
    def _stack(self, name):
        if name not in STACKS:
            raise RemoteError(f"no list {name}: interactions or processors")
        self._chosen()
        return name

    @edit
    def input_path(self, path):
        """What triggers the chosen binding (or the chosen part of a composite): a control path like Key/W or Pad/South."""
        self._binding()
        self._input.bindings.set_path(str(path).strip())

    @edit
    def input_part(self, part):
        """Make the chosen part of a composite another part: the two paths swap."""
        self._binding()
        self._input.bindings.swap_part(str(part))

    @edit
    def input_composite(self, kind):
        """Change the kind of the chosen composite binding, keeping its paths and processors."""
        self._binding()
        if kind not in input_bindings.COMPOSITES:
            raise RemoteError(f"no composite {kind}")
        self._input.bindings.convert(kind)

    @edit
    def input_param(self, key, value):
        """A parameter of the chosen composite binding (mode, minValue, maxValue, whichSideWins)."""
        if key not in input_bindings.COMPOSITE_PARAMS.get(input_bindings.kind_of(self._binding()), {}):
            raise RemoteError(f"no parameter {key}")
        self._input.bindings.change(**{key: value})

    @edit
    def input_stack_add(self, list, name):
        """Add an interaction (to the chosen action) or a processor (to the chosen binding, else to the action)."""
        table = input_bindings.INTERACTIONS if self._stack(list) == "interactions" else input_bindings.PROCESSORS
        if name not in table:
            raise RemoteError(f"no {list} named {name}")
        self._input.bindings.stack_add(list, name)

    @edit
    def input_stack_remove(self, list, index):
        """Remove an item of the interactions or processors list."""
        self._input.bindings.stack_remove(self._stack(list), int(index))

    @edit
    def input_stack_move(self, list, index, step):
        """Move an item of the list up (step −1) or down (+1)."""
        self._input.bindings.stack_move(self._stack(list), int(index), int(step))

    @edit
    def input_stack_change(self, list, index, key, value):
        """Change a parameter of an item of the list."""
        self._input.bindings.stack_change(self._stack(list), int(index), str(key), value)

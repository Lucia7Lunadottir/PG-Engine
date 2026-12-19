"""Команды пульта для вкладки «Логика»: полоска «Собрать» и то, что справа от графа, — переменные, интерфейсы, свои типы
(окно на C#: engine/src/PG.Editor/LogicPage). Сам граф — команды graph_… с section = logic (app/remote_graphs.py).

Узлы графа правятся через документ, с Ctrl+Z. Интерфейсы и типы — файлы проекта: их запись Ctrl+Z не отменяет,
как и раньше, поэтому это обычные команды, а не правки."""
from .logic_types import FIRST
from .remote_base import RemoteError, command, edit


class LogicCommands:
    @property
    def _logic(self):
        """Связка вкладки (app/logic.py): «Собрать», «Новая логика», «Свернуть в метод»."""
        return self.window.links.logic

    @property
    def _logic_page(self):
        return self._logic.page

    def _name(self, name):
        name = str(name).strip()
        if not name:
            raise RemoteError("the name is empty")
        return name

    # --- полоска сверху -------------------------------------------------------------------------------
    @command
    def logic_page_state(self):
        """What the Logic tab shows around the graph: the open file, the status line, variables of the graph, interfaces and custom types of the project."""
        return self._logic_page.state()

    @command
    def logic_build(self, name=""):
        """Build: save the graph, compile it to C# and build scripts. A graph without a file needs a name (it becomes the component's name): returns "name" when it was not given, otherwise "started" or "refused"."""
        if not self._logic_page.editor.file and not str(name).strip():
            return "name"
        return "started" if self._logic.build(str(name).strip()) else "refused"

    @command
    def logic_new(self, name):
        """Create Logic/<name>.pglogic with a starter graph and open it. False — no project is open."""
        return self._logic.new(self._name(name))

    @command
    def logic_collapse(self, name):
        """Collapse the selected nodes into a method with this name (one undo). False — impossible: the status line says why."""
        return self._logic.collapse(self._name(name))

    # --- переменные -----------------------------------------------------------------------------------
    @edit
    def logic_variable_add(self):
        """Add a variable with a free name in the middle of the visible graph and select it. Returns its id."""
        item = self._logic_page.variables.add()
        self.window.inspector.show_section("logic")
        return item

    @command
    def logic_variable_pick(self, id, show=False):
        """Select a variable of the open graph: the Inspector shows its name, type and value. show — also centre the graph on its node."""
        if not self._logic_page.variables.pick(str(id)):
            raise RemoteError(f"no variable {id} in the open logic graph")
        self.window.inspector.show_section("logic")
        if show:
            self._logic_page.editor.show_node(str(id))

    # --- интерфейсы -----------------------------------------------------------------------------------
    @command
    def logic_interface_choose(self, path):
        """Choose an interface in the list: its methods are shown below."""
        if not self._logic_page.interfaces.choose(str(path)):
            raise RemoteError(f"no interface {path}")

    @command
    def logic_interface_add(self, name):
        """Create an interface with one method Interact and compile it to C#. False — no project is open."""
        return self._logic_page.interfaces.add(self._name(name)) is not None

    @command
    def logic_interface_rename(self, name):
        """Rename the chosen interface: its file, its C# and every node that names it. False — the name is taken."""
        return self._logic_page.interfaces.rename(self._name(name))

    @command
    def logic_interface_methods(self, methods):
        """Write methods of the chosen interface: [{Name, Takes}]. A renamed method is followed by the nodes that call it."""
        self._logic_page.interfaces.write([dict(method) for method in methods])

    @edit
    def logic_interface_use(self, on):
        """The open graph implements the chosen interface (an Implements node is added) or no longer does."""
        self._logic_page.interfaces.toggle(bool(on))

    # --- свои типы ------------------------------------------------------------------------------------
    @command
    def logic_type_choose(self, path):
        """Choose a custom type in the list: its values or fields are shown below."""
        if not self._logic_page.types.choose(str(path)):
            raise RemoteError(f"no type {path}")

    @command
    def logic_type_add(self, kind, name):
        """Create an enum (kind = enum), a struct (kind = struct) or a .pgdata class (kind = data) with a starter and compile it to C#.
        False — no project is open."""
        if kind not in FIRST:
            raise RemoteError(f"no kind {kind}: enum, struct or data")
        return self._logic_page.types.add(kind, self._name(name)) is not None

    @command
    def logic_type_rename(self, name):
        """Rename the chosen type: its file, its C#, fields of other structs and every node that names it. False — the name is taken."""
        return self._logic_page.types.rename(self._name(name))

    @command
    def logic_type_rows(self, rows):
        """Write the chosen type: [{Name}] — values of an enum, [{Name, Type}] — fields of a struct."""
        types = self._logic_page.types
        if types.data is None:
            raise RemoteError("no type is chosen")
        types.write(types.data["kind"], [dict(row) for row in rows])

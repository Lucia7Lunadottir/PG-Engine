"""Команды пульта для окна графа (оно на C#: engine/src/PG.Editor/Graphs/GraphWindow.cs). section — чей граф:
shader, vfx или logic. Правки — через документ, с Ctrl+Z."""
from ..core import graph_kinds, schema
from .graph_search import fitting, listed
from .remote_base import RemoteError, command, edit

LINKS = {"shader": "shader_page", "vfx": "vfx_page", "graph": "graph_page", "logic": "logic_graph", "animator": "animator"}


class GraphCommands:
    def _graph(self, section):
        """Связка графа этого раздела."""
        if section not in LINKS:
            raise RemoteError(f"no graph {section}: shader, vfx, graph or logic")
        return getattr(self.window, LINKS[section])

    def _node(self, section, id):
        link = self._graph(section)
        if id not in link.nodes():
            raise RemoteError(f"no node {id} in the open {section} graph")
        return link

    @command
    def graph_state(self, section):
        """What the graph window shows: the open file, nodes with their ports, wires, the selection."""
        return self._graph(section).state()

    @command
    def graph_marks(self, section):
        """Marks over the graph that are not in its file: build problems, breakpoints, values at a stop, nodes that just ran, a node to centre on. version — of the graph itself."""
        link = self._graph(section)
        return {"version": link.version, **link.marks.state()}

    @command
    def graph_node_list(self, section, kind="", is_input=False):
        """Nodes for the search popup: [[category, [[name, caption, search words]]]]. kind — only nodes a wire of this kind fits (pulled from an input if is_input)."""
        link = self._graph(section)
        names = fitting(section, kind, bool(is_input)) if kind else None
        if section == graph_kinds.SECTION:             # свои виды: только узлы вида открытого файла
            own = graph_kinds.of_file(link.file)
            names = [name for name in (schema.GRAPHS[section] if names is None else names) if own and graph_kinds.split(name)[0] == own.name]
        return listed(section, names)

    @command
    def graph_select(self, section, ids, touch=False):
        """Select nodes and wires of the open graph. touch — by a click on a node: the Inspector shows it."""
        self._graph(section).select([str(item_id) for item_id in ids], bool(touch))

    @command
    def graph_view(self, section, x, y):
        """The window tells where the middle of its visible part is: nodes added from side panels land there."""
        self._graph(section).middle = (float(x), float(y))

    @command
    def graph_previews(self, section, on):
        """Show or hide node previews (Shader Graph)."""
        previews = self._graph(section).previews
        if previews is None:
            raise RemoteError(f"the {section} graph has no previews")
        previews.turn(bool(on))

    @command
    def graph_break(self, section, ids):
        """F9: toggle a breakpoint on these nodes (Logic)."""
        self._graph(section).break_wanted.emit([str(item_id) for item_id in ids])

    @edit
    def graph_add(self, section, kind, x, y, node="", port="", is_input=False):
        """Add a node at a point of the field; node and port — the wire it was dropped from: the first fitting port is connected. Returns its id."""
        link = self._graph(section)
        if kind not in schema.GRAPHS[section]:
            raise RemoteError(f"no {section} node {kind}")
        return link.edits.put(kind, float(x), float(y), str(node), str(port), bool(is_input))

    @edit
    def graph_move(self, section, places):
        """Nodes were dragged: {id: [x, y]}. One undo."""
        self._graph(section).edits.move({str(place_key): (float(at[0]), float(at[1])) for place_key, at in places.items()})

    @edit
    def graph_connect(self, section, source, output, target, input):
        """Connect an output to an input. False — they do not fit (kind, a loop, no such port)."""
        return self._graph(section).connect(str(source), str(output), str(target), str(input))

    @edit
    def graph_group(self, section, ids):
        """Put these nodes into a new group (a nested graph). Returns its id, or none when this graph has no groups."""
        return self._graph(section).edits.group([str(item_id) for item_id in ids])

    @command
    def graph_layer(self, section, do, id=""):
        """Layers of the open graph: do=open (id) opens a layer, do=add adds one (returns its id), do=settings shows
        the graph's own fields (or the layer id's fields) in the Inspector."""
        link = self._graph(section)
        if do == "open":
            return link.open_layer(str(id))
        if do == "add":
            return link.add_layer()
        if do == "settings":
            return link.select_settings(str(id))
        raise RemoteError("do is open, add or settings")

    @edit
    def graph_delete(self, section, ids):
        """Delete nodes and wires (with what depends on them: wires of a node, the inside of a group). One undo."""
        self._graph(section).remove([str(item_id) for item_id in ids])

    @command
    def graph_enter(self, section, group=""):
        """Open a group of nodes (empty — the top level). False — no such group."""
        return self._graph(section).enter(str(group))

    @edit
    def graph_frame(self, section, ids):
        """Put a comment frame around these nodes. Returns its id, or none when this graph has no frames."""
        return self._graph(section).edits.frame([str(item_id) for item_id in ids])

    @edit
    def graph_resize(self, section, id, width, height):
        """Resize a comment frame."""
        self._node(section, id).edits.resize(id, max(120.0, float(width)), max(80.0, float(height)))

"""Команды пульта для «Свойств» на новом интерфейсе (PG.Editor/Inspector): меню карточки, несколько полей разом,
якоря, материалы на объекте, слой и теги. Правки — через документ, поэтому отменяются обычным Ctrl+Z."""
from PyQt6.QtGui import QGuiApplication

from ..core import component_ops, layers, rects, schema
from ..core.document import replaced
from .remote_base import RemoteError, command, edit


class InspectorCommands:
    """Нужны _entity и _checked из EditCommands: оба — части одного пульта (RemoteCommands)."""

    @edit
    def set_many(self, ids, component, field, value, merge=None):
        """Change one field on several entities at once: one undo. For a vector only the changed numbers are applied,
        so each entity keeps its own other axes (like Unity with several selected)."""
        value = self._checked(component, field, value)
        last = self._entity(ids[-1])["components"].get(component, {}).get(field)
        changes = {}
        for i in ids:
            item = self._entity(i)
            if component not in item["components"]:
                raise RemoteError(f"entity {i} has no {component}")
            own = item["components"][component].get(field)
            new = value
            if _vector(own) and _vector(last) and _vector(value) and len(own) == len(last) == len(value):
                new = [v if v != was else mine for v, was, mine in zip(value, last, own)]
            changes[i] = replaced(item, ("components", component, field), new)
        self.doc.edit("agent", "scene", changes, ("remote", str(merge)) if merge else None)

    @edit
    def set_fields(self, id, component, values):
        """Change several fields of one component at once: one undo (a UI element's Position and Size)."""
        entity = self._entity(id)
        if component not in entity["components"]:
            raise RemoteError(f"entity has no {component}; use add_component")
        checked = {name: self._checked(component, name, value) for name, value in values.items()}
        component_ops.write(self.doc, [id], component, checked)

    @edit
    def anchor_rect(self, id, across, down, snap=False):
        """Change a UI element's anchors without moving it (Left/Center/Right/Stretch, Top/Center/Bottom/Stretch); snap — also stick it to them."""
        scene = self.doc.data["scene"]
        rect = self._entity(id)["components"].get(rects.RECT)
        if rect is None or across not in rects.ACROSS or down not in rects.DOWN:
            raise RemoteError("needs a RectTransform and anchors from Left/Center/Right/Stretch, Top/Center/Bottom/Stretch")
        parent = scene[id]["parent"]
        around = rects.box_of(scene, parent) if parent in scene else (0, 0, 1920, 1080)
        self.doc.patch("ui.anchors", "scene", id, ["components", rects.RECT], rects.anchored(rect, across, down, around, bool(snap)))

    @edit
    def set_material(self, key, path, value, merge=None):
        """Change one value of a material file (path inside it, like ["Values", "Tint"]); merge — same tag in a row is one undo."""
        record = self.doc.data["materials"].get(key)
        if record is None:
            raise RemoteError(f"material {key} is not open")
        self.doc.edit(f"change {path[-1]}", "materials", {key: replaced(record, tuple(path), value)}, ("remote", str(merge)) if merge else None)

    @edit
    def switch_component(self, id, component, on):
        """Switch a component on or off (the checkbox in its header)."""
        if component not in self._entity(id)["components"]:
            raise RemoteError(f"entity has no {component}")
        component_ops.switch(self.doc, [id], component, bool(on))

    @edit
    def reset_component(self, id, component):
        """Put every field of a component back to its default."""
        if component not in self._entity(id)["components"]:
            raise RemoteError(f"entity has no {component}")
        component_ops.reset(self.doc, [id], component)

    @edit
    def move_component(self, id, component, step):
        """Move a component up (-1) or down (1) in its entity's list."""
        if component not in self._entity(id)["components"]:
            raise RemoteError(f"entity has no {component}")
        component_ops.move(self.doc, [id], component, int(step))

    @command
    def copy_component(self, id, component):
        """Copy a component's values to the clipboard (as the card menu does)."""
        if component not in self._entity(id)["components"]:
            raise RemoteError(f"entity has no {component}")
        QGuiApplication.clipboard().setText(component_ops.to_text(self._entity(id), component))

    @edit
    def paste_component(self, id, component):
        """Paste values copied from the same kind of component."""
        if component not in self._entity(id)["components"]:
            raise RemoteError(f"entity has no {component}")
        if values := component_ops.from_text(QGuiApplication.clipboard().text(), component):
            component_ops.write(self.doc, [id], component, values)

    @command
    def open_code(self, component):
        """Open the script of a component from the project's code."""
        if not schema.is_project_component(component):
            raise RemoteError(f"{component} is not from the project's scripts")
        self.window.inspector.code_wanted.emit(component)

    @command
    def layers_and_tags(self):
        """The project's layers and tags: {layers, tags}."""
        data = layers.load(self.window.workspace.project)
        return {"layers": layers.all_layers(data), "tags": list(data["tags"])}

    @edit
    def set_layer(self, id, layer):
        """Put the entity on a layer (as Layer in the Inspector's header)."""
        self._entity(id)
        self.doc.patch("agent", "scene", id, ("layer",), str(layer))

    @edit
    def set_tags(self, id, tags):
        """The entity's tags, all at once."""
        self._entity(id)
        self.doc.patch("agent", "scene", id, ("tags",), [str(t) for t in tags])

    @command
    def edit_layers(self):
        """Open the project's list of layers and tags."""
        self.window.inspector.layers_wanted.emit()


def _vector(value):
    """Несколько чисел (место, поворот), а не список событий."""
    return isinstance(value, list) and bool(value) and all(isinstance(n, (int, float)) and not isinstance(n, bool) for n in value)

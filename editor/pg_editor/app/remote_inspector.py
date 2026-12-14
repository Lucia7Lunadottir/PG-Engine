"""Команды пульта для «Свойств» на новом интерфейсе (PG.Editor/Inspector): меню карточки, несколько полей разом,
якоря, материалы на объекте, слой и теги. Правки — через документ, поэтому отменяются обычным Ctrl+Z."""
import json

from PyQt6.QtGui import QGuiApplication

from ..core import component_ops, layers, prefabs, rects, schema, several
from ..kit import tr
from ..core.document import replaced
from ..panels.inspector.sources import SOURCES
from .remote_base import RemoteError, command, edit


class InspectorCommands:
    """Нужны _entity и _checked из EditCommands: оба — части одного пульта (RemoteCommands)."""

    @command
    def inspected(self, view=None):
        """What the Inspector shows now: scene objects, records of another section (material, model, data…), a script or a sound file.
        view — which Inspector window asks: an extra one (Another Inspector) keeps its own lock."""
        panel = self.window.inspector
        pinned = self.window.extensions.windows.pins.get(view)
        if pinned:                                  # «Ещё одни „Свойства“» закреплены на своём: не идут за выделением
            section, locked = pinned[0], True
            records = self.doc.data[section]
            ids = [i for i in pinned[1] if i in records]
        else:
            if getattr(self.window, "page_styles", False):
                return {"kind": "page", "element": self._page_element()}
            kind = panel.showing[0]
            if kind == "script":
                return {"kind": "script", "path": panel.showing[1]}
            if kind == "sound":
                return {"kind": "sound", "path": panel.showing[1], "loop": panel.showing[2]}
            section = panel.section
            records = self.doc.data[section]
            extra = view in self.window.extensions.windows.pins         # своё окно без замка идёт за выделением
            locked = panel.locked is not None and not extra
            ids = [i for i in (panel.locked[1] if locked else self.doc.selection[section]) if i in records]
        if section == "scene":
            # scripts_broken: скрипты проекта не собрались — плашка «поля могут быть старыми», как в старых «Свойствах»
            return {"kind": "scene", "ids": ids, "locked": locked, "scripts_broken": bool(schema.SCRIPTS["broken"])}
        groups = SOURCES[section].groups([records[i] for i in ids]) if ids else ()
        return {"kind": "section", "section": section, "ids": ids, "locked": locked, "view": view or "",
                "groups": [{"title": g.title, "path": list(g.path), "fields": schema.plain({g.title: g.fields})[g.title]} for g in groups]}

    def _page_element(self):
        """Выделенный элемент страницы интерфейса: тег, текст, атрибуты, свои стили и стили из CSS; None — не выделен."""
        model = self.window.ui_page.pages.model
        e = model.element
        if e is None:
            return None
        return {"tag": e["tag"], "text": e["text"], "writes": model.can_write(), "id": e["id"],
                "classes": [c for c in e["classes"] if not c.startswith("pg-")], "attributes": e["attributes"],
                "own": e["own"], "css": e["css"]}

    @edit
    def page_set(self, what, name, value, merge=None):
        """Change the picked page element: a style (what=style), an attribute (attribute) or its text (text); one undo."""
        model = self.window.ui_page.pages.model
        if model.element is None:
            raise RemoteError("no page element is picked")
        if what == "style":
            model.set_style({name: value}, merge=("page color", name) if merge else None)
        elif what == "attribute":
            model.set_attribute(name, value)
        elif what == "text":
            model.set_text(value)
        else:
            raise RemoteError("what is style, attribute or text")

    @command
    def timeline_shown(self):
        """Which timeline file the Timeline window shows now (opened from Project or the selected Director's): {path}; empty — none."""
        path = self.window.timeline.path
        return {"path": str(path) if path else ""}

    @command
    def timeline_preview(self, timeline, time, playing=False):
        """Show this moment of a timeline (its file as JSON text) in the Scene and Game views, like dragging the playhead.
        playing — the timeline is being played, not scrubbed: sounds are heard."""
        self.window.links.timelines.preview(json.loads(timeline), float(time), bool(playing))

    @command
    def inspector_lock(self, on, view=None):
        """Lock the Inspector on what it shows now (the lock button): selecting something else no longer changes it.
        view — which Inspector window: an extra one has its own lock."""
        windows = self.window.extensions.windows
        if view in windows.pins:
            windows.pin(view, bool(on))
        else:
            self.window.inspector.lock(bool(on))

    @command
    def prefab_state(self, id):
        """Whose copy the entity is: {name, modified}, or none."""
        instance = prefabs.find(self.doc, id)
        if instance is None:
            return None
        return {"name": instance.path.rsplit("/", 1)[-1].removesuffix(".pgprefab"), "modified": instance.is_modified()}

    @edit
    def prefab_action(self, id, what):
        """Apply the copy's changes to its prefab, or revert them (apply / revert)."""
        if what not in ("apply", "revert"):
            raise RemoteError("what is apply or revert")
        try:
            getattr(prefabs, what)(self.doc, id)
        except prefabs.PrefabError as error:
            raise RemoteError(str(tr(str(error)))) from error

    @command
    def graph_values(self, id):
        """Numbers a VFX Graph gives the entity (its named nodes): fields like a component's, or none."""
        effect = self._entity(id)["components"].get("VisualEffect")
        fields = schema.EFFECTS.get(effect.get("Graph", "")) if effect else None
        return schema.plain({"Values": fields})["Values"] if fields else []

    @command
    def section_get(self, section, id):
        """One record of a document section (a material, a model's settings, a data file…)."""
        record = self.doc.data.get(section, {}).get(id)
        if record is None:
            raise RemoteError(f"no {id} in {section}")
        return record

    @edit
    def section_set(self, section, ids, path, value, merge=None):
        """Change one value (path inside the record) in several records of a section at once: one undo."""
        records = self.doc.data.get(section, {})
        missing = [i for i in ids if i not in records]
        if missing or not ids:
            raise RemoteError(f"no {missing} in {section}")
        self.doc.edit(f"change {path[-1]}", section, {i: replaced(records[i], tuple(path), value) for i in ids}, ("remote", str(merge)) if merge else None)

    @edit
    def set_many(self, ids, component, field, value, merge=None):
        """Change one field on several entities at once: one undo. For a vector only the changed numbers are applied,
        so each entity keeps its own other axes."""
        value = self._checked(component, field, value)
        last = self._entity(ids[-1])["components"].get(component, {}).get(field)
        changes = {}
        for i in ids:
            item = self._entity(i)
            if component not in item["components"]:
                raise RemoteError(f"entity {i} has no {component}")
            own = item["components"][component].get(field)
            new = value
            if several.is_vector(own) and several.is_vector(last) and several.is_vector(value) and len(own) == len(last) == len(value):
                new = several.only_changed(last, value, own)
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


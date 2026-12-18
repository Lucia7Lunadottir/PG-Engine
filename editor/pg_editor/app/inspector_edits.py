"""
«Свойства», половина «экран → данные»: поле поменяли — записать в документ.

Что показано и у кого — знает связка «Свойств» (inspector_link.py); само окно — на C# (engine/src/PG.Editor/Inspector).
Все правки — через doc.edit, поэтому работает Ctrl+Z. Выделено несколько объектов — правка идёт всем.
"""
import time

from PyQt6.QtGui import QGuiApplication

from ..core import component_ops, several
from ..core.document import replaced
from . import heightmap_files

MERGE_TIME = .8                 # секунд: правки одного поля подряд (колесо, перетаскивание) — одна отмена


class InspectorEdits:
    def __init__(self, panel):
        self.panel = panel              # InspectorLink: какой раздел показан, сигнал command_wanted
        self.doc = panel.doc
        self.merge = (None, 0.0, 0)     # (что правили последним, когда, номер склейки)

    @property
    def section(self):
        return self.panel.section

    def merge_key(self, what):
        """Метка склейки для doc.edit: правки одного и того же, идущие подряд быстрее MERGE_TIME, — одна отмена.
        Иначе крутишь число колесом — и потом Ctrl+Z приходится жать сорок раз."""
        last, when, number = self.merge
        now = time.monotonic()
        if what != last or now - when > MERGE_TIME:
            number += 1
        self.merge = (what, now, number)
        return ("field", number)

    def patch(self, ids, path, value):
        """Поле path поменяли на value у объектов ids. path — путь внутри записи: ("components", "Light", "Range")."""
        records = self.doc.data[self.section]
        ids = [item_id for item_id in ids if item_id in records]
        if not ids:
            return
        shown = several.at(records[ids[-1]], path)          # что было показано в поле (у последнего выделенного)
        changes = {}
        for item_id in ids:
            changes[item_id] = replaced(records[item_id], path, self._new_value(shown, value, several.at(records[item_id], path)))
        events = isinstance(value, list) and all(isinstance(item, dict) for item in value)       # список событий: каждая правка — своя отмена
        merge = None if events else self.merge_key((tuple(ids), path))
        self.doc.edit(f"change {path[-1]}", self.section, changes, merge)

    @staticmethod
    def _new_value(shown, value, own):
        """Значение для одного из выделенных. У векторов меняется только тронутая ось: сдвинули X —
        у каждого объекта свой Y и Z остаются (several.only_changed)."""
        vectors = several.is_vector(own) and several.is_vector(shown)
        if vectors and len(own) == len(shown) == len(value):
            return several.only_changed(shown, value, own)
        return several.plain(value)

    def apply_set(self, ids, path, values):
        """Кнопка готового набора ([ComponentPreset] в PG.Game/Components/Presets): несколько полей компонента разом, одной отменой."""
        records = self.doc.data[self.section]
        changes = {}
        for item_id in ids:
            if item_id in records:
                merged = {**several.at(records[item_id], path), **values}
                changes[item_id] = replaced(records[item_id], path, merged)
        self.doc.edit("change", self.section, changes, self.merge_key((tuple(ids), path, tuple(values))))

    def component_action(self, ids, what, name):
        """Пункт меню «⋮» компонента name: убрать, сбросить, выше/ниже, копировать/вставить, кнопки компонента."""
        ids = [item_id for item_id in ids if item_id in self.doc.data["scene"]]
        if what in ("remove", "reset"):
            getattr(component_ops, what)(self.doc, ids, name)
        elif what in ("up", "down"):
            component_ops.move(self.doc, ids, name, -1 if what == "up" else 1)
        elif what in ("copy", "paste"):
            self._clipboard(ids, what, name)
        elif what.startswith("do:") and ids:
            self.panel.command_wanted.emit(what[3:], ids[-1])
        elif what in heightmap_files.ACTIONS and ids:
            heightmap_files.ACTIONS[what](self.panel.dialogs, self.doc, ids)

    def _clipboard(self, ids, what, name):
        """Copy Component / Paste Component Values: значения компонента текстом через буфер обмена."""
        clipboard = QGuiApplication.clipboard()
        if what == "copy":
            clipboard.setText(component_ops.to_text(self.doc.data["scene"][ids[-1]], name))
            return
        values = component_ops.from_text(clipboard.text(), name)
        if values:
            component_ops.write(self.doc, ids, name, values)

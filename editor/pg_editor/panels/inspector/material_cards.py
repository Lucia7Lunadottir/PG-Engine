"""Материалы объекта прямо в его «Свойствах»: поправил — изменился сам материал."""
from pathlib import Path

from PyQt6.QtWidgets import QVBoxLayout, QWidget

from ...core.assets import mesh_materials
from ...core import several
from ...core.document import replaced
from .material_card import MaterialCard
from .sources import SOURCES

SECTION = "materials"


class MaterialCards(QWidget):
    def __init__(self, inspector):
        super().__init__()
        self.inspector = inspector
        self.doc = inspector.doc
        self.signature = None
        self.cards = []
        self.column = QVBoxLayout(self)
        self.column.setContentsMargins(0, 0, 0, 0)
        self.column.setSpacing(0)

    def show_item(self, item):
        """item — запись объекта сцены."""
        groups = {key: list(SOURCES[SECTION].groups([self.doc.data[SECTION][key]])) for key in self._keys(item)}
        signature = [(key, g.title, [(f.name, str(f.default), f.locked) for f in g.fields]) for key, found in groups.items() for g in found]
        if signature != self.signature:
            self.signature = signature
            self._build(groups)
        for card in self.cards:
            card.show_values(self.doc.data[SECTION][card.key])

    def _keys(self, item):
        """Материалы объекта, прочитанные в документ."""
        mesh = item["components"].get("MeshRenderer")
        assets = getattr(self.inspector, "assets", None)
        project = self.inspector.project
        result = []
        for key in mesh_materials.used(self.doc, project, mesh) if mesh and assets else ():
            try:
                result.append(assets.files.open(self.doc, Path(project) / key))
            except (OSError, ValueError):
                continue                    # испорченный файл: о нём скажут, когда его откроют
        return result

    def _build(self, groups):
        while self.column.count():
            widget = self.column.takeAt(0).widget()
            widget.hide()
            widget.deleteLater()
        self.cards = []
        folds = self.inspector.material_folds
        for key, found in groups.items():
            card = MaterialCard(key, found, self.inspector, folds.get(key, len(groups) > 1))     # один открыт сразу, несколько — свёрнуты
            card.edited.connect(lambda path, value, k=key: self._edit(k, path, value))
            card.folded.connect(lambda on, k=key: folds.__setitem__(k, on))
            self.cards.append(card)
            self.column.addWidget(card)

    def _edit(self, key, path, value):
        record = self.doc.data[SECTION].get(key)
        if record is not None:
            if isinstance(value, dict) and isinstance(several.at(record, path), dict):
                value = {**several.at(record, path), **value}        # несколько полей разом: остальные значения записи остаются
            self.doc.edit(f"change {path[-1] if path else key}", SECTION, {key: replaced(record, path, value)}, self.inspector.edits.merge_key((key, path)))

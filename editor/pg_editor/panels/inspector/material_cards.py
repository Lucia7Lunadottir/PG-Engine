"""Материалы объекта прямо в его «Свойствах», как в Unity: поправил — изменился сам материал."""
from pathlib import Path

from PyQt6.QtCore import QSize
from PyQt6.QtWidgets import QLabel, QVBoxLayout, QWidget

from ...core import mesh_materials
from ...core.document import replaced
from ...kit import tr
from .component_card import ComponentCard
from .sources import SOURCES

SECTION = "materials"


class MaterialCards(QWidget):
    def __init__(self, inspector):
        super().__init__()
        self.inspector, self.doc, self.item, self.signature, self.cards = inspector, inspector.doc, None, None, []
        self.column = QVBoxLayout(self)
        self.column.setContentsMargins(0, 0, 0, 0)
        self.column.setSpacing(0)

    def show_item(self, item):
        """item — запись объекта сцены."""
        self.item = item
        groups = [(key, group) for key in self._keys() for group in SOURCES[SECTION].groups([self.doc.data[SECTION][key]])]
        signature = [(key, g.title, [(f.name, str(f.default), f.locked) for f in g.fields]) for key, g in groups]
        if signature != self.signature:
            self.signature = signature
            self._build(groups)
        for key, card in self.cards:
            card.show_values(self.doc.data[SECTION][key])

    def refresh(self):
        if self.item is not None:
            self.show_item(self.item)

    def _keys(self):
        """Материалы объекта, прочитанные в документ."""
        mesh, assets, project = self.item["components"].get("MeshRenderer"), getattr(self.inspector, "assets", None), self.inspector.project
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
        self.cards, last = [], None
        for key, group in groups:
            if key != last:
                title = QLabel(str(tr("materials.one", Path(key).stem)))
                title.setObjectName("cardTitle")
                title.setContentsMargins(14, 16, 14, 6)
                title.setMinimumSize(QSize(0, 40))
                self.column.addWidget(title)
                last = key
            fold = (SECTION, key, group.title)
            card = ComponentCard(group, self.inspector, fold in self.inspector.folded)
            card.edited.connect(lambda path, value, k=key: self._edit(k, path, value))
            card.folded.connect(lambda _name, on, f=fold: (self.inspector.folded.add if on else self.inspector.folded.discard)(f))
            self.cards.append((key, card))
            self.column.addWidget(card)

    def _edit(self, key, path, value):
        record = self.doc.data[SECTION].get(key)
        if record is not None:
            self.doc.edit(f"change {path[-1]}", SECTION, {key: replaced(record, path, value)}, self.inspector.merge_key((key, path)))

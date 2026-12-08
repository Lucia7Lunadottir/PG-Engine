"""Что внутри модели: сетки, материалы, кости, клипы, мимика. Как раскрытая модель в Unity."""
from pathlib import Path

from PyQt6.QtCore import QSize, Qt
from PyQt6.QtWidgets import QTreeWidget, QTreeWidgetItem

from ...core import glb
from ...kit import tr
from ...widgets.icons import picture

FILE = Qt.ItemDataRole.UserRole


class ModelContents(QTreeWidget):
    def __init__(self, model, materials, open_file):
        """materials: {название: файл .pgmat}; open_file(путь) — показать материал."""
        super().__init__()
        self.setHeaderHidden(True)
        self.setIconSize(QSize(16, 16))
        self.setColumnCount(2)
        self.setMinimumHeight(320)
        try:
            inside = glb.contents(model)
        except (OSError, ValueError):
            return
        self._group("mesh", "model.meshes", [(n, f"{c:,}".replace(",", " "), None) for n, c in inside["meshes"].items()])
        self._group("material", "model.materials", [(n, Path(materials[n]).name if n in materials else "", materials.get(n)) for n in inside["materials"]])
        self._group("animation", "model.clips", [(n, "", None) for n in inside["clips"]])
        self._group("hero", "model.shapes", [(n, "", None) for n in inside["shapes"]])
        if inside["bones"]:
            self._group("transform", "model.bones", [], str(inside["bones"]))
        self.resizeColumnToContents(0)
        self.itemDoubleClicked.connect(lambda item, _c: item.data(0, FILE) and open_file(item.data(0, FILE)))

    def _group(self, icon, key, items, note=None):
        if not items and note is None:
            return
        top = QTreeWidgetItem(self, [str(tr(key)), note or str(len(items))])
        top.setIcon(0, picture(icon))
        for name, about, file in items:
            row = QTreeWidgetItem(top, [name, about])
            row.setData(0, FILE, file)
        top.setExpanded(len(items) <= 8)

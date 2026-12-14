"""Какие кости двигает слой: дерево с галочками."""
from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import QCheckBox, QDialog, QDialogButtonBox, QLabel, QTreeWidget, QTreeWidgetItem, QVBoxLayout

from ...kit import call, tr
from ...widgets.framed import framed

ON = Qt.CheckState.Checked
OFF = Qt.CheckState.Unchecked


class MaskDialog(QDialog):
    """bones — [(кость, родитель)], родитель раньше ребёнка. mask — список костей или None, если двигает все."""

    def __init__(self, bones, mask, parent=None):
        super().__init__(parent)
        call(self.setWindowTitle, tr("animator.mask"))
        self.resize(420, 600)
        self.every = QCheckBox()
        self.tree = framed(QTreeWidget())
        self.items = {}
        call(self.every.setText, tr("animator.mask_all"))
        self.every.setChecked(mask is None)
        self.tree.setHeaderHidden(True)
        known = {name for name, _parent in bones}
        self.foreign = sorted(set(mask or ()) - known)         # костей этой модели нет, но маску не портим
        for name, above in bones:
            item = QTreeWidgetItem(self.items.get(above, self.tree), [name])
            item.setCheckState(0, ON if mask is None or name in mask else OFF)
            self.items[name] = item
        self.tree.expandAll()
        self.tree.itemChanged.connect(self._changed)
        self.every.toggled.connect(lambda on: self.tree.setEnabled(not on))
        self.tree.setEnabled(mask is not None)
        hint = QLabel()
        buttons = QDialogButtonBox(QDialogButtonBox.StandardButton.Ok | QDialogButtonBox.StandardButton.Cancel)
        call(hint.setText, tr("animator.mask_hint" if bones else "animator.mask_no_model"))
        hint.setWordWrap(True)
        hint.setObjectName("hint")
        buttons.accepted.connect(self.accept)
        buttons.rejected.connect(self.reject)
        column = QVBoxLayout(self)
        for widget in (self.every, hint, self.tree, buttons):
            column.addWidget(widget)

    def _changed(self, item, _column):
        """Галочка кости ставится и всем, кто на ней висит."""
        self.tree.blockSignals(True)
        line = [item]
        while line:
            one = line.pop()
            one.setCheckState(0, item.checkState(0))
            line += [one.child(n) for n in range(one.childCount())]
        self.tree.blockSignals(False)
        self.tree.viewport().update()

    def mask(self):
        if self.every.isChecked():
            return None
        return sorted([*self.foreign, *(name for name, item in self.items.items() if item.checkState(0) == ON)])

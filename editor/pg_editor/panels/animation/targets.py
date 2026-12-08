"""Слева в окне «Анимация»: что можно двигать. Кости, мимика, сам объект — и число для выбранного."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QLabel, QStackedWidget, QTreeWidget, QTreeWidgetItem, QVBoxLayout, QWidget

from ...core import anim_clip as ac
from ...core.schema import Field
from ...kit import call, tr
from ...widgets.fields import EDITORS

TARGET = Qt.ItemDataRole.UserRole


class AnimTargets(QWidget):
    picked = pyqtSignal(object)         # (вид, цель) или None
    edited = pyqtSignal(object)         # новое значение выбранного

    def __init__(self):
        super().__init__()
        self.tree, self.value, self.note, self.shape = QTreeWidget(), QStackedWidget(), QLabel(), None
        self.tree.setHeaderHidden(True)
        self.tree.currentItemChanged.connect(lambda item, _old: self.picked.emit(item.data(0, TARGET) if item else None))
        self.vector = EDITORS["vec3"](Field("value", "vec3", [0, 0, 0]))
        self.number = EDITORS["float"](Field("value", "float", 0, min=0, max=1))
        self.note.setWordWrap(True)
        self.note.setObjectName("hint")
        for widget in (self.note, self.vector, self.number):
            self.value.addWidget(widget)
        for editor in (self.vector, self.number):
            editor.edited.connect(self.edited)
        self.value.setMaximumHeight(64)
        column = QVBoxLayout(self)
        column.setContentsMargins(6, 6, 6, 6)
        column.addWidget(self.tree, 1)
        column.addWidget(self.value)

    def fill(self, joints, shapes):
        """None — двигать нечего."""
        groups = () if joints is None else (("anim.object", [(k, "") for k in ac.OBJECT]), ("anim.bones", [("Turn", j) for j in joints]),
                                            ("anim.face", [("Shape", s) for s in shapes]))
        shape = [(key, tuple(targets)) for key, targets in groups]
        if shape == self.shape:
            return
        self.shape = shape
        self.tree.clear()
        for key, targets in groups:
            if targets:
                top = QTreeWidgetItem(self.tree, [str(tr(key))])
                for kind, target in targets:
                    QTreeWidgetItem(top, [target or kind]).setData(0, TARGET, (kind, target))
                top.setExpanded(key == "anim.object")

    def explain(self, key):
        call(self.note.setText, tr(key))
        self.value.setCurrentWidget(self.note)

    def show_value(self, kind, value):
        editor = self.number if kind == "Shape" else self.vector
        editor.set_value(value)
        self.value.setCurrentWidget(editor)

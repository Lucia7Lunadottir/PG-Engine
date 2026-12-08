"""Дизайнер интерфейса игры: слева список элементов, справа экран."""
from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import QComboBox, QHBoxLayout, QPushButton, QSplitter, QVBoxLayout, QWidget

from ...core import schema
from ...kit import call, qt, tr
from .anchors import AnchorButton
from .tree import UiTree
from .view import SCREENS, UiView


class UiDesigner(QWidget):
    section = "ui"

    def __init__(self, doc):
        super().__init__()
        self.view = UiView(doc)
        self.tree = UiTree(self.view)
        self.tree.touched.connect(self.view.touched)
        split = QSplitter(Qt.Orientation.Horizontal)
        split.addWidget(self.tree)
        split.addWidget(self.view)
        split.setStretchFactor(1, 1)
        split.setSizes([220, 900])
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        column.addLayout(self._bar())
        column.addWidget(split, 1)
        qt.on_theme_change(self.view.recolor)

    def _bar(self):
        bar = QHBoxLayout()
        bar.setContentsMargins(12, 10, 12, 10)
        bar.setSpacing(8)
        for kind in schema.UI_TYPES:
            button = QPushButton()
            call(button.setText, tr(f"ui.{kind}"))
            button.clicked.connect(lambda _=False, k=kind: self.view.add(k))
            bar.addWidget(button)
        bar.addSpacing(16)
        wrap = QPushButton()
        call(wrap.setText, tr("ui.wrap"))
        wrap.clicked.connect(self.view.wrap)
        self.anchors = AnchorButton(self.view)
        bar.addWidget(wrap)
        bar.addWidget(self.anchors)
        bar.addStretch()
        self.screens = QComboBox()
        for name, w, h in SCREENS:
            self.screens.addItem(f"{name} — {w}×{h}", (w, h))
        call(self.screens.setToolTip, tr("ui.screen"))
        self.screens.activated.connect(lambda i: self.view.set_screen(*self.screens.itemData(i)))
        bar.addWidget(self.screens)
        return bar

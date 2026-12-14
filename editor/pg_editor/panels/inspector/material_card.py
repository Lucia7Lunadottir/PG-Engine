"""Один материал в «Свойствах» объекта: заголовок с шариком, под ним поля. Сворачивается целиком, отдельно от остальных."""
from pathlib import Path

from PyQt6.QtCore import QFileInfo, QSize, Qt, pyqtSignal
from PyQt6.QtWidgets import QFrame, QHBoxLayout, QLabel, QToolButton, QVBoxLayout, QWidget

from ...kit import tr
from ...widgets.thumbnails import Thumbnails
from .cards import CARDS
from .component_card import ComponentCard

BALL = QSize(36, 36)


class MaterialCard(QFrame):
    edited = pyqtSignal(tuple, object)      # путь внутри материала, значение
    folded = pyqtSignal(bool)

    def __init__(self, key, groups, inspector, closed):
        """key — файл материала; groups — группы его полей."""
        super().__init__()
        self.key = key
        self.inspector = inspector
        self.fields = []
        self.setObjectName("card")
        self.arrow = QToolButton()
        self.ball = QLabel()
        self.body = QWidget()
        self.arrow.clicked.connect(self._toggle)
        self.pictures = Thumbnails(self)
        self.pictures.ready.connect(lambda _path: self._show_ball())
        column = QVBoxLayout(self)
        inside = QVBoxLayout(self.body)
        for layout in (column, inside):
            layout.setContentsMargins(0, 0, 0, 0)
            layout.setSpacing(0)
        column.addSpacing(10)
        column.addWidget(self._head())
        column.addWidget(self.body)
        for group in groups:
            card = CARDS.get(group.title, ComponentCard)(group, inspector, (key, group.title) in inspector.folded)
            card.edited.connect(self.edited)
            # несколько полей разом (шейдер: файл и встроенный) — одной правкой всей группы
            card.ready_set.connect(lambda path, values: self.edited.emit(tuple(path), values))
            card.folded.connect(lambda name, on: (inspector.folded.add if on else inspector.folded.discard)((key, name)))
            self.fields.append(card)
            inside.addWidget(card)
        self.fold(closed)
        self._show_ball()

    def _head(self):
        head = QWidget()
        row = QHBoxLayout()
        title = QLabel(str(tr("materials.one", Path(self.key).stem)))
        head.setObjectName("cardHead")
        head.setLayout(row)
        head.setToolTip(self.key)
        head.mousePressEvent = lambda e: e.button() == Qt.MouseButton.LeftButton and self._toggle()
        row.setContentsMargins(6, 4, 6, 4)
        row.setSpacing(8)
        title.setObjectName("cardTitle")
        self.ball.setFixedSize(BALL)
        for widget in (self.arrow, self.ball):
            row.addWidget(widget)
        row.addWidget(title, 1)
        return head

    def _show_ball(self):
        icon = self.pictures.icon(QFileInfo(str(Path(self.inspector.project) / self.key)))
        if icon:
            self.ball.setPixmap(icon.pixmap(BALL))

    def _toggle(self):
        self.fold(not self.body.isHidden())
        self.folded.emit(self.body.isHidden())

    def fold(self, on):
        self.body.setHidden(on)
        self.arrow.setText("▸" if on else "▾")

    def show_values(self, record):
        for card in self.fields:
            card.show_values(record)

"""Таблица «Кто с кем сталкивается»: треугольник галочек, как матрица слоёв физики. Строки — слои по порядку, столбцы — те же
слои с конца; у каждой пары одна клетка. С линиями и заголовками (её снимок 10.12: «не хватает границ у таблицы»)."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QAbstractItemView, QCheckBox, QHBoxLayout, QHeaderView, QTableWidget, QWidget

from ..core import layers
from ..widgets.framed import framed

CELL = 34


class CollisionTable(QTableWidget):
    toggled = pyqtSignal(str, str, bool)        # пара слоёв и «сталкиваются ли»

    def __init__(self):
        super().__init__()
        framed(self)
        self.boxes = {}
        self.setEditTriggers(QAbstractItemView.EditTrigger.NoEditTriggers)
        self.setSelectionMode(QAbstractItemView.SelectionMode.NoSelection)
        self.setFocusPolicy(Qt.FocusPolicy.NoFocus)
        for header in (self.horizontalHeader(), self.verticalHeader()):
            header.setSectionResizeMode(QHeaderView.ResizeMode.Fixed)
            header.setHighlightSections(False)
        self.horizontalHeader().setDefaultSectionSize(CELL + 40)
        self.verticalHeader().setDefaultSectionSize(CELL)
        self.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        self.setVerticalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)

    def show_data(self, data):
        names = layers.all_layers(data)
        if self.verticalHeaderItem(0) and [self.verticalHeaderItem(i).text() for i in range(self.rowCount())] == names:
            for (a, b), box in self.boxes.items():            # те же слои: только галочки (сигнал мог прийти от одной из них)
                box.setChecked(layers.collides(data, a, b))
            return
        self.clear()
        self.boxes = {}
        self.setRowCount(len(names))
        self.setColumnCount(len(names))
        self.setVerticalHeaderLabels(names)
        self.setHorizontalHeaderLabels(list(reversed(names)))
        for y, a in enumerate(names):
            for x, b in enumerate(reversed(names[y:])):
                self.setCellWidget(y, x, self._cell(a, b, layers.collides(data, a, b)))
        self._fit()

    def _fit(self):
        """Ровно по клеткам: без пустого поля под последней строкой."""
        frame = 2 * self.frameWidth()
        self.setFixedSize(self.verticalHeader().sizeHint().width() + self.horizontalHeader().length() + frame,
                          self.horizontalHeader().sizeHint().height() + self.verticalHeader().length() + frame)

    def _cell(self, a, b, on):
        cell = QWidget()
        row = QHBoxLayout()
        box = QCheckBox()
        row.setContentsMargins(0, 0, 0, 0)
        row.addWidget(box, 0, Qt.AlignmentFlag.AlignCenter)
        cell.setLayout(row)
        box.setChecked(on)
        box.setToolTip(f"{a} + {b}")
        box.clicked.connect(lambda checked: self.toggled.emit(a, b, checked))
        self.boxes[a, b] = box
        return cell

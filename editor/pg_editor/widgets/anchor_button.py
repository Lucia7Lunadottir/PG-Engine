"""Выбор якорей картинкой, как в UGUI. С Alt элемент заодно прижимается к ним."""
from PyQt6.QtCore import QRectF, QSize, Qt, pyqtSignal
from PyQt6.QtGui import QGuiApplication, QIcon, QPainter, QPixmap
from PyQt6.QtWidgets import QGridLayout, QMenu, QToolButton, QWidget, QWidgetAction

from ..core.rects import ACROSS, DOWN
from ..kit import call, qt, tr

SIZE = 34
SPOT = {"Left": (.15, .4), "Top": (.15, .4), "Center": (.35, .65), "Right": (.6, .85), "Bottom": (.6, .85), "Stretch": (.15, .85), None: (.3, .7)}


def anchor_icon(x, y):
    picture = QPixmap(SIZE, SIZE)
    picture.fill(Qt.GlobalColor.transparent)
    painter = QPainter(picture)
    painter.setPen(qt.theme_color("subtext"))
    painter.drawRect(QRectF(2, 2, SIZE - 5, SIZE - 5))
    (x0, x1), (y0, y1) = SPOT[x], SPOT[y]
    painter.fillRect(QRectF(x0 * SIZE, y0 * SIZE, (x1 - x0) * SIZE, (y1 - y0) * SIZE), qt.theme_color("accent"))
    painter.end()
    return QIcon(picture)


class AnchorButton(QToolButton):
    chosen = pyqtSignal(str, str, bool)         # по горизонтали, по вертикали, прижать ли

    def __init__(self):
        super().__init__()
        self.setPopupMode(QToolButton.ToolButtonPopupMode.InstantPopup)
        self.setIconSize(QSize(30, 30))
        call(self.setToolTip, tr("ui.anchors"))
        self.menu_ = QMenu(self)
        self.menu_.aboutToShow.connect(self._fill)
        self.setMenu(self.menu_)
        self.show_anchors("Center", "Center")

    def show_anchors(self, x, y):
        self.setIcon(anchor_icon(x, y))

    def _fill(self):
        self.menu_.clear()
        grid = QWidget()
        cells = QGridLayout(grid)
        cells.setSpacing(4)
        for row, y in enumerate(DOWN):
            for column, x in enumerate(ACROSS):
                cell = QToolButton()
                cell.setIcon(anchor_icon(x, y))
                cell.setIconSize(QSize(SIZE, SIZE))
                cell.clicked.connect(lambda _=False, x=x, y=y: self._choose(x, y))
                cells.addWidget(cell, row, column)
        action = QWidgetAction(self.menu_)
        action.setDefaultWidget(grid)
        self.menu_.addAction(action)

    def _choose(self, x, y):
        self.menu_.close()
        self.chosen.emit(x, y, bool(QGuiApplication.keyboardModifiers() & Qt.KeyboardModifier.AltModifier))

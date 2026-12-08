"""Выбор якорей картинкой, как в UGUI: элемент держится за край, середину или растягивается."""
from PyQt6.QtCore import QRectF, QSize, Qt
from PyQt6.QtGui import QIcon, QPainter, QPixmap
from PyQt6.QtWidgets import QGridLayout, QMenu, QToolButton, QWidget, QWidgetAction

from ...core import ui_ops
from ...kit import call, qt, tr

ACROSS, DOWN = ("Left", "Center", "Right", "Stretch"), ("Top", "Center", "Bottom", "Stretch")
SIZE = 34
SPOT = {"Left": (.15, .4), "Top": (.15, .4), "Center": (.35, .65), "Right": (.6, .85), "Bottom": (.6, .85), "Stretch": (.15, .85)}


def anchor_icon(x, y):
    picture = QPixmap(SIZE, SIZE)
    picture.fill(Qt.GlobalColor.transparent)
    p = QPainter(picture)
    p.setPen(qt.theme_color("subtext"))
    p.drawRect(QRectF(2, 2, SIZE - 5, SIZE - 5))
    (x0, x1), (y0, y1) = SPOT[x], SPOT[y]
    p.fillRect(QRectF(x0 * SIZE, y0 * SIZE, (x1 - x0) * SIZE, (y1 - y0) * SIZE), qt.theme_color("accent"))
    p.end()
    return QIcon(picture)


class AnchorButton(QToolButton):
    def __init__(self, view):
        super().__init__()
        self.view = view
        self.setPopupMode(QToolButton.ToolButtonPopupMode.InstantPopup)
        self.setIconSize(QSize(22, 22))
        call(self.setToolTip, tr("ui.anchors"))
        self.menu_ = QMenu(self)
        self.menu_.aboutToShow.connect(self._fill)
        self.setMenu(self.menu_)
        view.doc.selected.connect(lambda section: section == "ui" and self._show())
        view.doc.changed.connect(lambda section, _ids: section == "ui" and self._show())
        qt.on_theme_change(lambda _theme: self._show())
        self._show()

    def _show(self):
        chosen = self.view.doc.selection["ui"]
        items = self.view.doc.data["ui"]
        one = items.get(chosen[-1]) if chosen else None
        self.setEnabled(one is not None)
        self.setIcon(anchor_icon(one["anchor_x"], one["anchor_y"]) if one else anchor_icon("Center", "Center"))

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
                cell.clicked.connect(lambda _=False, x=x, y=y: self.choose(x, y))
                cells.addWidget(cell, row, column)
        action = QWidgetAction(self.menu_)
        action.setDefaultWidget(grid)
        self.menu_.addAction(action)

    def choose(self, x, y):
        ids = list(self.view.doc.selection["ui"])
        ui_ops.anchor(self.view.doc, ids, self.view.rects, {i: self.view.parent_box(i) for i in ids}, x, y)
        self.menu_.close()

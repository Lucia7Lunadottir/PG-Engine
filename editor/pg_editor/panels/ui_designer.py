"""Дизайнер интерфейса игры: как Figma, с якорями как в UGUI."""
from PyQt6.QtCore import QPointF, QRectF, Qt
from PyQt6.QtGui import QColor, QPen
from PyQt6.QtWidgets import (QComboBox, QGraphicsItem, QGraphicsRectItem, QHBoxLayout, QPushButton,
                             QVBoxLayout, QWidget)

from .. import schema
from ..document import new_id
from ..kit import call, qt, tr
from .canvas import SectionView

SCREENS = (("Steam Deck", 1280, 800), ("Full HD", 1920, 1080), ("Android", 2400, 1080))
SNAP = 8
HANDLE = 12


def layout_axis(anchor, offset, size, screen):
    """(начало, размер) по одной оси. Stretch: offset — отступ с обеих сторон."""
    if anchor == "Stretch":
        return offset, max(8.0, screen - 2 * offset)
    if anchor == "Center":
        return (screen - size) / 2 + offset, size
    if anchor in ("Right", "Bottom"):
        return screen - size - offset, size
    return offset, size


def offset_axis(anchor, start, size, screen):
    """Обратно: экранное положение -> отступ от якоря."""
    if anchor == "Center":
        return start - (screen - size) / 2
    if anchor in ("Right", "Bottom"):
        return screen - size - start
    return start


class UiItem(QGraphicsItem):
    def __init__(self, view, item_id, data):
        super().__init__()
        self.view, self.item_id, self.kind, self.data_ = view, item_id, data["type"], data
        self.rect, self.resizing, self.dragging = QRectF(), False, False
        flags = QGraphicsItem.GraphicsItemFlag
        self.setFlags(flags.ItemIsMovable | flags.ItemIsSelectable | flags.ItemSendsGeometryChanges)

    def load(self, data):
        self.prepareGeometryChange()
        self.data_ = data
        sw, sh = self.view.screen_size
        x, w = layout_axis(data["anchor_x"], data["x"], data["w"], sw)
        y, h = layout_axis(data["anchor_y"], data["y"], data["h"], sh)
        self.rect = QRectF(0, 0, w, h)
        self.setPos(x, y)
        self.setZValue(data["order"])
        self.update()

    def boundingRect(self):
        return self.rect.adjusted(-2, -2, HANDLE, HANDLE)

    def handle(self):
        return QRectF(self.rect.right() - HANDLE / 2, self.rect.bottom() - HANDLE / 2, HANDLE, HANDLE)

    def paint(self, p, _option, _widget=None):
        d, r = self.data_, self.rect
        radius = min(d.get("radius", 0), r.width() / 2, r.height() / 2)
        if "color" in d:
            p.setOpacity(d["opacity"])
            p.setPen(Qt.PenStyle.NoPen)
            color = QColor(d["color"])
            if "value" in d:
                p.setBrush(color.darker(280))
                p.drawRoundedRect(r, radius, radius)
                p.setClipRect(QRectF(0, 0, r.width() * d["value"], r.height()))
            p.setBrush(color)
            p.drawRoundedRect(r, radius, radius)
            p.setClipping(False)
            p.setOpacity(1)
        if "text" in d:
            font = p.font()
            font.setPixelSize(d["font_size"])
            p.setFont(font)
            p.setPen(QColor(d["text_color"]))
            p.drawText(r, Qt.AlignmentFlag.AlignCenter | Qt.TextFlag.TextWordWrap, d["text"])
        if self.isSelected():
            pen = QPen(qt.theme_color("accent"), 2)
            pen.setCosmetic(True)
            p.setPen(pen)
            p.setBrush(Qt.BrushStyle.NoBrush)
            p.drawRect(r)
            p.setBrush(qt.theme_color("accent"))
            p.drawRect(self.handle())

    def itemChange(self, change, value):
        if change == QGraphicsItem.GraphicsItemChange.ItemPositionChange and self.dragging:
            return QPointF(round(value.x() / SNAP) * SNAP, round(value.y() / SNAP) * SNAP)
        return super().itemChange(change, value)

    def mousePressEvent(self, e):
        self.resizing = self.isSelected() and self.handle().contains(e.pos())
        self.dragging = True
        super().mousePressEvent(e)

    def mouseMoveEvent(self, e):
        if not self.resizing:
            return super().mouseMoveEvent(e)
        self.prepareGeometryChange()
        self.rect = QRectF(0, 0, max(SNAP, round(e.pos().x() / SNAP) * SNAP),
                           max(SNAP, round(e.pos().y() / SNAP) * SNAP))
        self.update()

    def mouseReleaseEvent(self, e):
        super().mouseReleaseEvent(e)
        resized, self.resizing, self.dragging = self.resizing, False, False
        self.view.commit([self] if resized else self.scene().selectedItems())


class UiView(SectionView):
    def __init__(self, doc):
        super().__init__(doc, "ui")
        self.frame = QGraphicsRectItem()
        self.frame.setZValue(-1e9)
        self.scene().addItem(self.frame)
        self.set_screen(*SCREENS[0][1:])

    def make_item(self, item_id, data):
        return UiItem(self, item_id, data)

    def set_screen(self, w, h):
        self.screen_size = (w, h)
        self.frame.setRect(0, 0, w, h)
        self.recolor()
        self.setSceneRect(-w, -h, 3 * w, 3 * h)
        self.sync()
        self.fit()

    def recolor(self, _theme=None):
        self.frame.setBrush(qt.theme_color("base"))
        self.frame.setPen(QPen(qt.theme_color("surface2"), 2))

    def fit(self):
        self.fitInView(self.frame.rect().adjusted(-40, -40, 40, 40), Qt.AspectRatioMode.KeepAspectRatio)

    def showEvent(self, e):
        super().showEvent(e)
        self.fit()

    def commit(self, items):
        """Записать в документ то, что изменили мышью."""
        sw, sh = self.screen_size
        changes = {}
        for item in items:
            old = self.doc.data["ui"][item.item_id]
            x, w = layout_axis(old["anchor_x"], old["x"], old["w"], sw)
            y, h = layout_axis(old["anchor_y"], old["y"], old["h"], sh)
            if (item.pos().x(), item.pos().y(), item.rect.width(), item.rect.height()) == (x, y, w, h):
                continue
            new = self.doc.copy("ui", item.item_id)
            for pos, size, anchor, start, length, screen in (
                    ("x", "w", "anchor_x", item.pos().x(), item.rect.width(), sw),
                    ("y", "h", "anchor_y", item.pos().y(), item.rect.height(), sh)):
                if new[anchor] != "Stretch":    # растянутый размер задаёт экран
                    new[size] = length
                new[pos] = offset_axis(new[anchor], start, length, screen)
            changes[item.item_id] = new
        self.doc.edit(tr("edit.move"), "ui", changes)
        self.sync()

    def add(self, kind):
        item_id = new_id()
        data = {"type": kind, "order": self.doc.next_order("ui"), **schema.defaults(schema.UI_TYPES[kind])}
        data["x"] = round((self.screen_size[0] - data["w"]) / 2 / SNAP) * SNAP
        data["y"] = round((self.screen_size[1] - data["h"]) / 2 / SNAP) * SNAP
        self.doc.edit(tr("edit.create"), "ui", {item_id: data})
        self.doc.select("ui", [item_id])
        return item_id


class UiDesigner(QWidget):
    section = "ui"

    def __init__(self, doc):
        super().__init__()
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        bar = QHBoxLayout()
        bar.setContentsMargins(12, 10, 12, 10)
        bar.setSpacing(8)
        self.view = UiView(doc)
        for kind in schema.UI_TYPES:
            button = QPushButton()
            call(button.setText, tr(f"ui.{kind}"))
            button.clicked.connect(lambda _=False, k=kind: self.view.add(k))
            bar.addWidget(button)
        bar.addStretch()
        self.screens = QComboBox()
        for name, w, h in SCREENS:
            self.screens.addItem(f"{name} — {w}×{h}", (w, h))
        call(self.screens.setToolTip, tr("ui.screen"))
        self.screens.activated.connect(lambda i: self.view.set_screen(*self.screens.itemData(i)))
        bar.addWidget(self.screens)
        column.addLayout(bar)
        column.addWidget(self.view, 1)
        qt.on_theme_change(self.view.recolor)

"""RectTransform в «Свойствах»: якоря картинкой и четыре числа. Что они значат, зависит от якорей."""
from PyQt6.QtWidgets import QFormLayout, QGridLayout, QHBoxLayout, QWidget

from ...core import rects, several
from ...widgets.anchor_button import AnchorButton
from ...widgets.number_box import DragLabel, FloatBox
from .component_card import ComponentCard

FAR = 100000


class RectCard(ComponentCard):
    def _fields(self, context):
        self.context = context
        self.boxes = []
        self.names = []
        self.form = QFormLayout()
        self.headers = []
        self.form.setVerticalSpacing(4)
        self.form.setHorizontalSpacing(8)
        top = QWidget()
        grid = QGridLayout()
        row = QHBoxLayout(top)
        row.setContentsMargins(0, 0, 0, 0)
        row.setSpacing(10)
        self.anchors = AnchorButton()
        self.anchors.chosen.connect(self._anchor)
        row.addWidget(self.anchors)
        row.addLayout(grid, 1)
        for n in range(4):
            box = FloatBox(-FAR, FAR)
            label = DragLabel("", box)
            box.valueChanged.connect(lambda v, n=n: self._number(n, v))
            box.forced.connect(lambda v, n=n: self._number(n, v))
            self.boxes.append(box)
            self.names.append(label)
            grid.addWidget(label, n // 2 * 2, n % 2)
            grid.addWidget(box, n // 2 * 2 + 1, n % 2)
        self.form.addRow(top)
        for field in self.group.fields:
            if field.name not in ("Position", "Size"):
                self._field(field, context)
        return self.form

    # --- показать ------------------------------------------------------------------------
    def show_values(self, item):
        super().show_values(item)
        r = self.values
        self.anchors.show_anchors(*rects.names_of(r))
        for n, (name, value) in enumerate(self._four(r)):
            self.names[n].setText(name)
            self.boxes[n].blockSignals(True)
            self.boxes[n].setValue(value)
            self.boxes[n].blockSignals(False)
            self.boxes[n].mixed = False

    def show_mixed(self, items):
        super().show_mixed(items)
        fours = [[v for _n, v in self._four({**self.values, **item["components"].get(rects.RECT, {})})] for item in items]
        for n, box in enumerate(self.boxes):
            if any(f[n] != fours[-1][n] for f in fours):
                box.show_mixed()

    @staticmethod
    def _stretched(r):
        return r["AnchorMin"][0] != r["AnchorMax"][0], r["AnchorMin"][1] != r["AnchorMax"][1]

    def _four(self, r):
        """Четыре числа: места и размеры или отступы от краёв."""
        (wide, high), (x, y), (w, h), (px, py) = self._stretched(r), r["Position"], r["Size"], r["Pivot"]
        yield ("Left", x - w * px) if wide else ("Pos X", x)
        yield ("Top", -(y + h * (1 - py))) if high else ("Pos Y", y)
        yield ("Right", -(x + w * (1 - px))) if wide else ("Width", w)
        yield ("Bottom", y - h * py) if high else ("Height", h)

    # --- правка ----------------------------------------------------------------------------
    def _number(self, n, value):
        r = self.values
        stretched = self._stretched(self.values)
        position = list(r["Position"])
        size = list(r["Size"])
        axis = n % 2
        if not stretched[axis]:
            # одна ось одного поля: у других выделенных остальное своё (её 11.12: правка двух кнопок давала обеим одно место и размер)
            name, vector = ("Position", position) if n < 2 else ("Size", size)
            vector[axis] = value
            self.edited.emit((*self.group.path, name), several.Forced(vector, axis))
            return
        else:
            low, high = self._margins(r, axis)
            if axis == 0:
                low, high = (value, high) if n == 0 else (low, -value)
            else:
                low, high = (low, -value) if n == 1 else (value, high)
            size[axis] = high - low
            position[axis] = low + size[axis] * r["Pivot"][axis]
        self.ready_set.emit(self.group.path, {"Position": position, "Size": size})

    @staticmethod
    def _margins(r, axis):
        low = r["Position"][axis] - r["Size"][axis] * r["Pivot"][axis]
        return low, low + r["Size"][axis]

    def _anchor(self, x, y, snap):
        scene = self.context.doc.data["scene"]
        for item_id in self.context.ids:
            parent = scene[item_id]["parent"]
            around = rects.box_of(scene, parent) if parent in scene else (0, 0, 1920, 1080)
            new = rects.anchored(scene[item_id]["components"][rects.RECT], x, y, around, snap)
            self.context.doc.patch("ui.anchors", "scene", item_id, ["components", rects.RECT], new)

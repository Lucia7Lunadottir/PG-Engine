"""Показывает окно расширения: дерево элементов, которое прислал C#. Новый элемент = метод + строка в BUILDERS."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QBoxLayout, QFrame, QHBoxLayout, QLabel, QProgressBar, QPushButton, QSizePolicy, QVBoxLayout, QWidget

from ...core import schema
from ...widgets.fields import EDITORS

NUMBER_LIMIT = 1e9


def _structure(node):
    """Что изменится — придётся строить заново; остальное обновляется на месте."""
    return node["id"], node["kind"], node["style"].get("direction"), tuple(node.get("options", ())), tuple(map(_structure, node["children"]))


class ExtensionView(QWidget):
    acted = pyqtSignal(int, object)         # элемент, новое значение

    def __init__(self, context):
        """context знает doc и project: они нужны полям-ссылкам."""
        super().__init__()
        self.context, self.shape, self.parts = context, None, {}
        self.column = QVBoxLayout(self)
        self.column.setContentsMargins(0, 0, 0, 0)

    def show_tree(self, root):
        shape = _structure(root)
        if shape != self.shape:
            self.shape, self.parts = shape, {}
            while self.column.count():
                old = self.column.takeAt(0).widget()
                if old:
                    old.hide()
                    old.deleteLater()       # не сразу: событие могло прийти от кнопки внутри
            self.column.addWidget(self._make(root))
            self.column.addStretch()
        self._update(root)

    # --- построить --------------------------------------------------------------------
    def _make(self, node):
        kind = node["kind"]
        build = {"box": self._box, "foldout": self._foldout, "label": self._label, "help": self._label, "button": self._button,
                 "separator": self._separator, "progress": self._progress}.get(kind, self._field if kind in EDITORS else self._label)
        widget = self.parts[node["id"]] = build(node)
        widget.setObjectName(f"element{node['id']}")
        return widget

    def _fill(self, layout, node):
        for child in node["children"]:
            widget = self._make(child)
            in_row = layout.direction() == QBoxLayout.Direction.LeftToRight       # в ряду поля делят место поровну, в столбике — по своей высоте
            layout.addWidget(widget, int(child["style"].get("grow", 1 if in_row and (child["kind"] in EDITORS or child["kind"] == "button") else 0)))

    def _box(self, node):
        box = QWidget()
        row = node["style"].get("direction") == "Row"
        layout = QBoxLayout(QBoxLayout.Direction.LeftToRight if row else QBoxLayout.Direction.TopToBottom, box)
        layout.setContentsMargins(0, 0, 0, 0)
        layout.setSpacing(6)
        self._fill(layout, node)
        return box

    def _foldout(self, node):
        outer = QWidget()
        outer.head, outer.body = QPushButton(), QWidget()
        outer.head.setSizePolicy(QSizePolicy.Policy.Expanding, QSizePolicy.Policy.Fixed)
        outer.head.setStyleSheet("text-align: left; font-weight: 600; background: transparent; border: none;")
        outer.head.clicked.connect(lambda: self.acted.emit(node["id"], outer.body.isHidden()))
        column, inside = QVBoxLayout(outer), QVBoxLayout(outer.body)
        column.setContentsMargins(0, 0, 0, 0)
        inside.setContentsMargins(14, 0, 0, 0)
        self._fill(inside, node)
        column.addWidget(outer.head)
        column.addWidget(outer.body)
        return outer

    def _label(self, _node):
        label = QLabel()
        label.setWordWrap(True)
        return label

    def _button(self, node):
        button = QPushButton()
        button.clicked.connect(lambda _=False: self.acted.emit(node["id"], True))
        return button

    def _separator(self, _node):
        line = QFrame()
        line.setFrameShape(QFrame.Shape.HLine)
        return line

    def _progress(self, _node):
        bar = QProgressBar()
        bar.setRange(0, 1000)
        return bar

    def _field(self, node):
        limits = {"min": node["min"], "max": node["max"], "slider": True} if "min" in node else {"min": -NUMBER_LIMIT, "max": NUMBER_LIMIT}
        editor = EDITORS[node["kind"]](schema.Field(node["label"], node["kind"], node["value"], options=tuple(node.get("options", ())), **limits))
        editor.attach(self.context)
        editor.edited.connect(lambda value: self.acted.emit(node["id"], value))
        line = QWidget()
        line.editor, line.caption = editor, editor.label()
        line.setSizePolicy(QSizePolicy.Policy.Preferred, QSizePolicy.Policy.Maximum)
        row = QHBoxLayout(line)
        row.setContentsMargins(0, 0, 0, 0)
        line.caption.setHidden(not node["label"])
        row.addWidget(line.caption, 2)
        row.addWidget(editor, 3)
        return line

    # --- обновить -------------------------------------------------------------------------
    def _update(self, node):
        widget, kind, look = self.parts[node["id"]], node["kind"], node["style"]
        if hasattr(widget, "editor"):
            widget.caption.setText(node["label"])
            widget.editor.set_value(node["value"])
        elif kind == "foldout":
            widget.head.setText(("▾  " if node["value"] else "▸  ") + node["label"])
            widget.body.setHidden(not node["value"])
        elif kind == "progress":
            widget.setFormat(node["label"])
            widget.setValue(round(node["value"] * 1000))
        elif "label" in node:
            widget.setText(node["label"])
        widget.setEnabled(node["enabled"])
        widget.setToolTip(node["tip"])
        widget.setHidden(bool(look.get("hidden")))
        self._dress(widget, node, look)
        for child in node["children"]:
            self._update(child)

    @staticmethod
    def _dress(widget, node, look):
        for name, fix in (("width", widget.setFixedWidth), ("height", widget.setFixedHeight)):
            if name in look:
                fix(int(look[name]))
        rules = [f"{css}: {look[name]}{unit};" for name, css, unit in (
            ("background", "background-color", ""), ("color", "color", ""), ("font", "font-size", "px"), ("radius", "border-radius", "px"), ("padding", "padding", "px")) if name in look]
        if look.get("bold"):
            rules.append("font-weight: bold;")
        if node["kind"] == "help":
            rules.append("border: 1px solid palette(mid); padding: 8px;")
        sheet = f"#{widget.objectName()} {{ {' '.join(rules)} }}" if rules else ""
        if widget.styleSheet() != sheet:
            widget.setStyleSheet(sheet)

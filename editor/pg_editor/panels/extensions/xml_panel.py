"""Собирает панель из описания .pgpanel. Новый элемент = метод + строка в ELEMENTS."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QFrame, QHBoxLayout, QLabel, QPushButton, QScrollArea, QToolButton, QVBoxLayout, QWidget

from ...core import schema
from ...core.document import replaced
from ...widgets.fields import EDITORS


class XmlPanel(QScrollArea):
    run = pyqtSignal(str)               # команды нажатой кнопки

    def __init__(self, doc):
        super().__init__()
        # bound: [(компонент, редактор, строка)]
        self.doc = doc
        self.project = None
        self.bound = []
        self.setWidgetResizable(True)
        doc.selected.connect(lambda section: section == "scene" and self.refresh())
        doc.changed.connect(lambda section, _ids: section == "scene" and self.refresh())
        doc.loaded.connect(self.refresh)

    @property
    def item_id(self):
        ids = [entity_id for entity_id in self.doc.selection["scene"] if entity_id in self.doc.data["scene"]]
        return ids[-1] if ids else None

    def show_panel(self, node, style=""):
        self.bound = []
        page = QWidget()
        page.setObjectName("inspectorPage")
        column = QVBoxLayout(page)
        column.setContentsMargins(10, 10, 10, 10)
        for child in node.children:
            self._add(column, child)
        column.addStretch()
        page.setStyleSheet(style)
        self.setWidget(page)
        self.refresh()

    def show_error(self, text):
        self.bound = []
        label = QLabel(f"⚠  {text}")
        label.setWordWrap(True)
        label.setMargin(14)
        self.setWidget(label)

    # --- элементы ---------------------------------------------------------------------
    def _add(self, layout, node):
        widget = {"Row": self._box, "Column": self._box, "Foldout": self._foldout, "Label": self._label, "Title": self._label,
                  "Button": self._button, "Field": self._field, "Separator": self._separator, "Space": self._space}[node.kind](node)
        if "style" in node.values:
            widget.setStyleSheet(node.values["style"])
        if "class" in node.values:
            widget.setProperty("class", node.values["class"])
        layout.addWidget(widget)

    def _box(self, node):
        box = QWidget()
        layout = QHBoxLayout(box) if node.kind == "Row" else QVBoxLayout(box)
        layout.setContentsMargins(0, 0, 0, 0)
        for child in node.children:
            self._add(layout, child)
        return box

    def _foldout(self, node):
        outer = QWidget()
        head = QToolButton()
        column = QVBoxLayout(outer)
        column.setContentsMargins(0, 0, 0, 0)
        body = self._box(node)

        def turn(on):
            body.setVisible(on)
            head.setText(("▾  " if on else "▸  ") + node.values["title"])
        head.setCheckable(True)
        column.addWidget(head)
        column.addWidget(body)
        head.toggled.connect(turn)
        is_open = node.values.get("open", "true") != "false"
        head.setChecked(is_open)
        turn(is_open)
        return outer

    def _label(self, node):
        label = QLabel(node.values["text"])
        label.setWordWrap(True)
        if node.kind == "Title":
            label.setObjectName("cardTitle")
        return label

    def _button(self, node):
        button = QPushButton(node.values["text"])
        button.setToolTip(node.values.get("hint", node.values["run"]))
        button.clicked.connect(lambda _=False: self.run.emit(node.values["run"]))
        return button

    def _field(self, node):
        """Поле компонента выделенного объекта: то же, что в «Свойствах»."""
        component = node.values["component"]
        name = node.values["name"]
        spec = next((field for field in schema.COMPONENTS.get(component, ()) if field.name == name and field.kind in EDITORS), None)
        if spec is None:
            return QLabel(f"⚠  нет поля {component}.{name}")
        editor = EDITORS[spec.kind](spec)
        line = QWidget()
        editor.attach(self)
        editor.edited.connect(lambda value: self._write(component, name, value))
        row = QHBoxLayout(line)
        row.setContentsMargins(0, 0, 0, 0)
        row.addWidget(QLabel(node.values.get("label", name)), 1)
        row.addWidget(editor, 2)
        self.bound.append((component, editor, line))
        return line

    def _separator(self, _node):
        line = QFrame()
        line.setFrameShape(QFrame.Shape.HLine)
        return line

    def _space(self, _node):
        gap = QWidget()
        gap.setFixedHeight(12)
        return gap

    # --- связь с объектом -----------------------------------------------------------------
    def refresh(self):
        item = self.doc.data["scene"].get(self.item_id) or {"components": {}}
        for component, editor, line in self.bound:
            values = item["components"].get(component)
            line.setVisible(values is not None)
            if values is not None:
                editor.set_value(values.get(editor.field.name, editor.field.default))

    def _write(self, component, name, value):
        if self.item_id:
            self.doc.edit(f"change {name}", "scene", {
                self.item_id: replaced(self.doc.data["scene"][self.item_id], ("components", component, name), value)}, ("panel", component, name))

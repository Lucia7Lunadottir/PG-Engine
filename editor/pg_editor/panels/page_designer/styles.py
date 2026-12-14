"""Свойства элемента страницы. Серым — что сказано в CSS; впишешь своё — оно главнее."""
from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import QComboBox, QFormLayout, QHBoxLayout, QLabel, QLineEdit, QScrollArea, QVBoxLayout, QWidget

from ...kit import call, tr
from ...widgets.color import ColorButton

# группа -> свойства; список после имени — варианты, "color" — цвет
GROUPS = {
    "place": (("position", ("", "absolute", "relative")), ("left", ()), ("top", ()), ("right", ()), ("bottom", ()), ("width", ()), ("height", ()), ("margin", ()), ("padding", ())),
    "children": (("display", ("", "flex", "block", "none")), ("flex-direction", ("", "row", "column")), ("gap", ()), ("justify-content", ("", "start", "center", "end", "space-between", "space-evenly")),
                 ("align-items", ("", "stretch", "start", "center", "end")), ("flex", ()), ("overflow", ("", "hidden", "auto"))),
    "look": (("background", "color"), ("opacity", ()), ("border", ()), ("border-radius", ()), ("box-shadow", ()), ("background-image", ())),
    "words": (("color", "color"), ("font-size", ()), ("font-weight", ("", "normal", "bold")), ("font-style", ("", "normal", "italic")), ("font-family", ()), ("text-align", ("", "left", "center", "right")),
              ("letter-spacing", ()), ("line-height", ()), ("text-transform", ("", "none", "uppercase")), ("text-shadow", ())),
    "motion": (("transition", ()), ("transform", ()), ("animation", ())),
}
ATTRIBUTES = ("id", "class", "onclick", "onchange", "src", "placeholder")


class Combo(QComboBox):
    def wheelEvent(self, e):
        e.ignore()


class StyleForm(QScrollArea):
    def __init__(self, model):
        super().__init__()
        self.model = model
        self.busy = False
        self.lines = {}
        self.colors = {}
        self.choices = {}
        self.setWidgetResizable(True)
        self.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        page = QWidget()
        page.setObjectName("inspectorPage")
        column = QVBoxLayout(page)
        column.setContentsMargins(12, 8, 12, 12)
        column.setSpacing(8)
        self.name = QLabel()
        self.text = QLineEdit()
        self.name.setObjectName("cardTitle")
        column.addWidget(self.name)
        column.addLayout(self._main())
        for group, fields in GROUPS.items():
            column.addSpacing(6)
            column.addWidget(self._title(group))
            column.addLayout(self._group(fields))
        column.addStretch()
        self.setWidget(page)
        self.page = page
        model.picked.connect(self.refresh)
        self.refresh()

    # --- из чего состоит -----------------------------------------------------------------
    @staticmethod
    def _title(group):
        label = QLabel()
        label.setObjectName("cardTitle")
        call(label.setText, tr(f"page.{group}"))
        return label

    @staticmethod
    def _form():
        form = QFormLayout()
        form.setVerticalSpacing(4)
        form.setHorizontalSpacing(8)
        return form

    def _main(self):
        form = self._form()
        label = QLabel()
        call(label.setText, tr("page.text"))
        form.addRow(label, self.text)
        self.text.editingFinished.connect(lambda: self.text.isModified() and self.model.set_text(self.text.text()))
        self.attributes = {}
        for name in ATTRIBUTES:
            box = self.attributes[name] = QLineEdit()
            box.editingFinished.connect(lambda n=name, b=box: b.isModified() and self.model.set_attribute(n, b.text().strip()))
            form.addRow(name, box)
        self.main = form
        return form

    def _group(self, fields):
        form = self._form()
        for name, kind in fields:
            form.addRow(name, self._choice(name, kind) if isinstance(kind, tuple) and kind else self._line(name, kind == "color"))
        return form

    def _choice(self, name, options):
        box = self.choices[name] = Combo()
        box.addItems(options)
        box.activated.connect(lambda _i: self.model.set_style({name: box.currentText()}))
        return box

    def _line(self, name, colored):
        box = self.lines[name] = QLineEdit()
        box.editingFinished.connect(lambda: box.isModified() and self.model.set_style({name: box.text().strip()}))
        if not colored:
            return box
        both = QWidget()
        button = ColorButton()
        self.colors[name] = button
        button.setFixedWidth(84)
        button.edited.connect(lambda value: self.model.set_style({name: value}, merge=("page color", name)))
        row = QHBoxLayout(both)
        row.setContentsMargins(0, 0, 0, 0)
        row.addWidget(box, 1)
        row.addWidget(button)
        return both

    # --- показать -------------------------------------------------------------------------
    def refresh(self):
        element = self.model.element
        self.page.setEnabled(element is not None)
        self.name.setText(element["tag"] if element else str(tr("page.nothing")))
        own, css = (element["own"], element["css"]) if element else ({}, {})
        for name, box in self.lines.items():
            if not box.hasFocus() or not box.isModified():
                box.setText(own.get(name, ""))
            box.setPlaceholderText(css.get(name, ""))
        for name, box in self.choices.items():
            value = own.get(name) or css.get(name, "")
            box.setCurrentIndex(max(0, box.findText(value.replace("flex-", "") if name != "flex-direction" else value)))
        for name, button in self.colors.items():
            value = own.get(name) or css.get(name, "")
            button.show_color(value if value.startswith("#") and len(value) == 7 else "#000000")
        writes = self.model.can_write()
        self.text.setEnabled(writes)
        if not self.text.hasFocus() or not self.text.isModified():
            self.text.setText(element["text"] if writes else "")
        self._show_attributes(element)

    def _show_attributes(self, element):
        for name, box in self.attributes.items():
            value = "" if not element else element["id"] if name == "id" else " ".join(c for c in element["classes"] if not c.startswith("pg-")) if name == "class" else element["attributes"].get(name, "")
            if not box.hasFocus() or not box.isModified():
                box.setText(value)
            tag = element["tag"] if element else ""
            self.main.setRowVisible(box, {"src": tag == "img", "placeholder": tag == "input", "onchange": tag in ("input", "select")}.get(name, True))

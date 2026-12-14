"""Левая часть «Аниматора»: слои и параметры."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QHBoxLayout, QLabel, QLineEdit, QListWidget, QMenu, QScrollArea, QTabWidget, QToolButton, QVBoxLayout, QWidget

from ...core.anim import controller as ctl
from ...kit import call, tr
from ...widgets.number_box import FloatBox


class AnimatorLists(QTabWidget):
    layer_chosen = pyqtSignal(int)
    edited = pyqtSignal(object)         # новый контроллер
    mask_wanted = pyqtSignal(int)       # слой

    def __init__(self):
        super().__init__()
        self.controller = None
        self.shape = None
        self.boxes = {}
        self.layers = QListWidget()
        self.page = QScrollArea()
        self.page.setWidgetResizable(True)
        self.layers.currentRowChanged.connect(lambda row: row >= 0 and self.layer_chosen.emit(row))
        self.mask = self._button("", lambda: self.mask_wanted.emit(self.layers.currentRow()))
        call(self.mask.setText, tr("animator.mask_button"))
        self.weight = FloatBox(0, 1)
        self.weight.valueChanged.connect(self._set_weight)
        for key, widget in (("animator.layers", self._layer_page()), ("animator.parameters", self._parameter_page())):
            call(self.addTab, widget, tr(key))

    def _button(self, text, slot):
        button = QToolButton()
        button.setText(text)
        button.clicked.connect(lambda _=False: slot())
        return button

    def _layer_page(self):
        page = QWidget()
        row = QHBoxLayout()
        column = QVBoxLayout(page)
        label = QLabel()
        call(label.setText, tr("animator.weight"))
        for widget in (self._button("+", self._add_layer), self._button("✕", self._remove_layer), label, self.weight, self.mask):
            row.addWidget(widget)
        row.addStretch()
        column.addLayout(row)
        column.addWidget(self.layers)
        return page

    def _parameter_page(self):
        page = QWidget()
        column = QVBoxLayout(page)
        add = QToolButton()
        add.setText("+")
        add.setPopupMode(QToolButton.ToolButtonPopupMode.InstantPopup)
        menu = QMenu(add)
        for kind in ctl.TYPES:
            menu.addAction(kind, lambda k=kind: self.controller and self.edited.emit(ctl.add_parameter(self.controller, k)))
        add.setMenu(menu)
        column.addWidget(add)
        column.addWidget(self.page)
        return page

    # --- показать -----------------------------------------------------------------------
    def show_controller(self, controller, layer):
        self.controller = controller
        names = [one["name"] for one in controller["layers"]] if controller else []
        if [self.layers.item(i).text() for i in range(self.layers.count())] != names:
            self.layers.blockSignals(True)
            self.layers.clear()
            self.layers.addItems(names)
            self.layers.blockSignals(False)
        self.layers.blockSignals(True)
        self.layers.setCurrentRow(layer)
        self.layers.blockSignals(False)
        self.weight.blockSignals(True)
        self.weight.setValue(1 if layer == 0 or not controller else controller["layers"][layer]["weight"])
        self.weight.setEnabled(layer > 0)
        self.mask.setEnabled(layer > 0)
        self.weight.blockSignals(False)
        shape = repr(controller["parameters"]) if controller else ""
        if shape != self.shape:
            self.shape = shape
            self._build_parameters()

    def _build_parameters(self):
        page = QWidget()
        self.boxes = {}
        page.setObjectName("inspectorPage")
        column = QVBoxLayout(page)
        column.setContentsMargins(4, 4, 4, 4)
        for p in self.controller["parameters"] if self.controller else ():
            column.addLayout(self._parameter(p))
        column.addStretch()
        old = self.page.takeWidget()
        self.page.setWidget(page)
        if old:
            old.hide()
            old.deleteLater()

    def _parameter(self, p):
        row = QHBoxLayout()
        name = QLineEdit(p["name"])
        name.editingFinished.connect(lambda: name.isModified() and self.edited.emit(ctl.rename_parameter(self.controller, p["name"], name.text().strip())))
        if p["type"] in ("Bool", "Trigger"):
            value = QCheckBox()
            value.setChecked(p["default"] > .5)
            value.clicked.connect(lambda on: self._set_default(p["name"], float(on)))
        else:
            value = FloatBox(-1e6, 1e6)
            value.setFixedWidth(64)
            value.setValue(p["default"])
            value.valueChanged.connect(lambda v: self._set_default(p["name"], v))
        self.boxes[p["name"]] = value
        row.addWidget(name, 1)
        row.addWidget(value)
        row.addWidget(self._button("✕", lambda: self.edited.emit(ctl.remove_parameter(self.controller, p["name"]))))
        return row

    def show_live(self, values):
        """Значения во время игры."""
        for p, value in zip(self.controller["parameters"], values):
            box = self.boxes.get(p["name"])
            if box is None or box.hasFocus():
                continue
            box.blockSignals(True)
            box.setChecked(value > .5) if isinstance(box, QCheckBox) else box.setValue(value)
            box.blockSignals(False)

    # --- править -----------------------------------------------------------------------------
    def _set_default(self, name, value):
        self.edited.emit({**self.controller, "parameters": [{**p, "default": value} if p["name"] == name else p for p in self.controller["parameters"]]})

    def _set_weight(self, value):
        row = self.layers.currentRow()
        if self.controller and row > 0:
            self.edited.emit(ctl.with_layer(self.controller, row, {**self.controller["layers"][row], "weight": value}))

    def _add_layer(self):
        if self.controller:
            self.edited.emit({**self.controller, "layers": [*self.controller["layers"], ctl.layer(f"Layer {len(self.controller['layers'])}")]})

    def _remove_layer(self):
        row = self.layers.currentRow()
        if self.controller and row > 0:         # основной слой есть всегда
            self.edited.emit({**self.controller, "layers": [one for n, one in enumerate(self.controller["layers"]) if n != row]})

    def keyPressEvent(self, e):
        if e.key() == Qt.Key.Key_Delete and self.layers.hasFocus():
            self._remove_layer()
        else:
            super().keyPressEvent(e)

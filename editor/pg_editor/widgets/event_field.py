"""Событие (GameEvent) в «Свойствах»: что вызвать, у какого объекта и с каким значением."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QComboBox, QFrame, QHBoxLayout, QLabel, QPushButton, QToolButton, QVBoxLayout, QWidget

from ..core import asset_kinds, schema
from ..kit import call, tr
from .reference_fields import EntityEditor

START = {"": None, "float": 0.0, "int": 0, "bool": False, "str": "", "entity": ""}


def start(kind):
    """Значение, с которого начинается поле: ассет (asset:Scene…) — пустой путь, как у файла."""
    return "" if asset_kinds.is_asset(kind) else START.get(kind)


def argument_field(kind):
    """Поле значения для вызова: ассет — выбор файла его расширений (её правило 14.12: ассеты не текстом)."""
    if asset_kinds.is_asset(kind):
        return schema.Field("Value", "file", "", options=tuple(asset_kinds.KINDS[kind]["files"]))
    return schema.Field("Value", kind, START[kind])


def calls_for(entity):
    """Что можно вызвать у объекта: {«Door.Open»: что нужно методу}."""
    owned = ["Object", *(entity["components"] if entity else ())]
    return {f"{name}.{method}": kind for name in owned for method, kind in schema.CALLS.get(name, {}).items()}


class EventRow(QFrame):
    edited = pyqtSignal(dict)
    removed = pyqtSignal()

    def __init__(self, record, context):
        super().__init__()
        # не сверху: fields.py сам знает про этот файл
        from .fields import EDITORS
        self.record = record
        self.context = context
        self.method = QComboBox()
        self.setObjectName("card")
        column = QVBoxLayout(self)
        top = QHBoxLayout()
        bottom = QHBoxLayout()
        remove = QToolButton()
        column.setContentsMargins(6, 6, 6, 6)
        self.target = EntityEditor(schema.Field("Object", "entity", ""))
        self.target.attach(context)
        self.target.set_value(record["object"])
        self.target.edited.connect(lambda object_id: self.edited.emit({**self.record, "object": object_id, "call": "", "value": None}))
        remove.setText("✕")
        remove.clicked.connect(lambda: self.removed.emit())
        top.addWidget(self.target, 1)
        top.addWidget(remove)
        self.known = calls_for(context.doc.data["scene"].get(record["object"]))
        self.method.addItems([str(tr("event.nothing")), *self.known])
        if record["call"] and record["call"] not in self.known:
            self.method.addItem(record["call"])             # метод переименовали в коде: не теряем, что было выбрано
        self.method.setCurrentText(record["call"] or str(tr("event.nothing")))
        self.method.activated.connect(self._pick)
        bottom.addWidget(self.method, 1)
        kind = self.known.get(record["call"], "")
        field = argument_field(kind) if kind in EDITORS or asset_kinds.is_asset(kind) else None
        self.argument = EDITORS[field.kind](field) if field else None
        if self.argument:
            self.argument.attach(context)
            self.argument.set_value(record["value"] if type(record["value"]) is type(start(kind)) else start(kind))
            self.argument.edited.connect(lambda argument_value: self.edited.emit({**self.record, "value": argument_value}))
            bottom.addWidget(self.argument, 1)
        column.addLayout(top)
        column.addLayout(bottom)

    def _pick(self, index):
        name = self.method.itemText(index) if index else ""
        self.edited.emit({**self.record, "call": name, "value": start(self.known.get(name, ""))})


class EventEditor(QWidget):
    edited = pyqtSignal(object)

    def __init__(self, field):
        super().__init__()
        self.field = field
        self.context = None
        self.value = []
        self.rows = []
        self.shown = None
        self.column, add = QVBoxLayout(self), QPushButton()
        self.column.setContentsMargins(0, 0, 0, 0)
        self.column.setSpacing(6)
        call(add.setText, tr("event.add"))
        add.clicked.connect(lambda: self.add())
        self.column.addWidget(add)

    def label(self):
        return QLabel(schema.label(self.field.name))

    def attach(self, context):
        self.context = context

    def add(self):
        """Новый вызов: сначала у этого же объекта."""
        item = self.context.item_id if self.context and self.context.item_id in self.context.doc.data["scene"] else None
        self.edited.emit([*self.value, {"object": item or "", "call": "", "value": None}])

    def set_value(self, value):
        self.value = [{"object": str(record.get("object", "")), "call": str(record.get("call", "")), "value": record.get("value")} for record in value if isinstance(record, dict)] if isinstance(value, list) else []
        scene = self.context.doc.data["scene"] if self.context else {}
        # перестраиваемся, только если поменялось само устройство: иначе поле теряло бы ввод
        shape = [(record["object"], record["call"], tuple(calls_for(scene.get(record["object"])).items())) for record in self.value]
        if shape == self.shown:
            for row, record in zip(self.rows, self.value):
                row.record = record
                if row.argument and type(record["value"]) is type(row.argument.field.default):
                    row.argument.set_value(record["value"])
            return
        self.shown = shape
        for old in self.rows:
            old.hide()
            old.deleteLater()           # не сразу: сигнал мог прийти от неё
        self.rows = []
        for index, record in enumerate(self.value):
            row = EventRow(record, self.context)
            row.edited.connect(lambda new, row_index=index: self.edited.emit([new if index == row_index else record for index, record in enumerate(self.value)]))
            row.removed.connect(lambda row_index=index: self.edited.emit([record for index, record in enumerate(self.value) if index != row_index]))
            self.column.insertWidget(index, row)
            self.rows.append(row)

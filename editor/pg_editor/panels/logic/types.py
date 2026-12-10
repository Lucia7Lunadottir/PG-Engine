"""Свои типы «Логики» справа от графа, под интерфейсами (её 11.12, «Логика» до production, пункт 6).

Сверху — типы проекта, «＋ Перечисление» и «＋ Структура». Выбрала строку — ниже её значения (перечисление) или поля
с типами (структура), тем же списком, что в «Свойствах». Правка сразу пишет файл и его C#. Что такое тип и какие у него
узлы — core/logic_types.py; переменную такого типа выбирают в её поле Type."""
from pathlib import Path

from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QHBoxLayout, QInputDialog, QLabel, QListWidget, QListWidgetItem, QPushButton, QVBoxLayout, QWidget

from ...core import logic_types as types
from ...core.schema import Field
from ...kit import call, tr
from ...panels.project.file_ops import free_path
from ...widgets.framed import framed
from ...widgets.list_field import ListEditor

PATH = Qt.ItemDataRole.UserRole


def _editor(kind):
    """Список значений перечисления или полей структуры (у поля — тип: обычный или перечисление проекта)."""
    if kind == "enum":
        return ListEditor(Field("values", "list", [], item=(Field("Name", "str", "Value"),)))
    options = (*types.MEMBER_TYPES, *types.enums())
    return ListEditor(Field("fields", "list", [], item=(Field("Name", "str", "Field"), Field("Type", "enum", "float", options=options))))


class TypesPanel(QWidget):
    changed = pyqtSignal()          # тип поменялся — его C# собран заново

    def __init__(self, project):
        """project — функция: папка открытого проекта или None."""
        super().__init__()
        self.project, self.editor = project, None
        self.column = QVBoxLayout(self)
        self.column.setContentsMargins(10, 10, 10, 10)
        title, self.list, buttons = QLabel(), framed(QListWidget()), QHBoxLayout()
        title.setObjectName("cardTitle")
        call(title.setText, tr("logic.types"))
        for key, kind in (("logic.add_enum", "enum"), ("logic.add_struct", "struct")):
            button = QPushButton()
            call(button.setText, tr(key))
            button.clicked.connect(lambda _c=False, k=kind: self.add(k))
            buttons.addWidget(button)
        self.list.setMaximumHeight(120)
        self.list.currentItemChanged.connect(lambda *_: self.show_type())
        self.hint = QLabel()
        self.hint.setObjectName("hint")
        self.hint.setWordWrap(True)
        call(self.hint.setText, tr("logic.types_hint"))
        self.column.addWidget(title)
        self.column.addWidget(self.list)
        self.column.addLayout(buttons)
        self.column.addWidget(self.hint)

    def chosen(self):
        item = self.list.currentItem()
        return Path(item.data(PATH)) if item else None

    def refresh(self):
        keep, root = self.chosen(), self.project()
        self.list.blockSignals(True)
        self.list.clear()
        types.all_in(root)
        for path in sorted(Path(root).rglob(f"*{types.SUFFIX}")) if root else ():
            data = types.load(path)
            row = QListWidgetItem(f"{path.stem}   ·   {str(tr('logic.kind_' + data['kind']))}")
            row.setData(PATH, str(path))
            self.list.addItem(row)
            if keep and path == keep:
                self.list.setCurrentItem(row)
        self.list.blockSignals(False)
        if self.list.currentItem() is None and self.list.count():
            self.list.setCurrentRow(0)
        self.show_type()

    def show_type(self):
        """Под списком — редактор выбранного типа: свой для перечисления и для структуры."""
        if self.editor is not None:
            self.editor.setParent(None)
            self.editor.deleteLater()
            self.editor = None
        path = self.chosen()
        if path is None:
            return
        data = types.load(path)
        self.editor = _editor(data["kind"])
        rows = [{"Name": v} for v in data["values"]] if data["kind"] == "enum" else data["fields"]
        self.editor.set_value(rows)
        self.editor.edited.connect(lambda value, k=data["kind"]: self.write(k, value))
        self.column.insertWidget(self.column.indexOf(self.hint), self.editor)

    def add(self, kind):
        root = self.project()
        if not root:
            return
        start = "State" if kind == "enum" else "Stats"
        name, ok = QInputDialog.getText(self, str(tr("logic.type_title")), str(tr("logic.type_ask")), text=start)
        if not ok or not name.strip():
            return
        path = free_path(Path(root) / types.FOLDER, types.clean(name.strip(), start), types.SUFFIX)
        first = {"kind": "enum", "values": ["Idle", "Walk"]} if kind == "enum" else {"kind": "struct", "fields": [{"Name": "Health", "Type": "float"}]}
        types.save(path, first)
        types.compile_all(root)
        self.refresh()
        self.list.setCurrentRow(next(n for n in range(self.list.count()) if self.list.item(n).data(PATH) == str(path)))
        self.changed.emit()

    def write(self, kind, rows):
        path = self.chosen()
        if path is None:
            return
        data = {"kind": kind, "values": [r.get("Name", "") for r in rows]} if kind == "enum" else \
            {"kind": kind, "fields": [{"Name": r.get("Name", ""), "Type": r.get("Type", "float")} for r in rows]}
        types.save(path, types.load_from(data))
        types.compile_all(self.project())
        self.changed.emit()

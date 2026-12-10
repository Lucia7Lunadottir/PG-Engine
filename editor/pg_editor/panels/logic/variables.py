"""Переменные «Логики» — как My Blueprint в Unreal (её 10.12: «переменные ставить непонятно как»).

Переменная — узел Variable в графе: у компонента она становится полем в «Свойствах» объекта. Здесь их список и кнопка
«＋ Переменная»; щёлкни строку — переменная выделится, и её имя, тип и значение правятся в «Свойствах». Тип «Объект» —
ссылка на другой объект сцены: его выбирают (или перетаскивают из «Иерархии») в «Свойствах» объекта с этой логикой."""
from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import QLabel, QListWidget, QListWidgetItem, QPushButton, QVBoxLayout, QWidget

from ...kit import call, tr
from ...widgets.framed import framed

ID = Qt.ItemDataRole.UserRole


class VariablesPanel(QWidget):
    def __init__(self, doc, editor):
        super().__init__()
        self.doc, self.editor = doc, editor
        column = QVBoxLayout(self)
        column.setContentsMargins(10, 10, 10, 10)
        title, self.list, add = QLabel(), framed(QListWidget()), QPushButton()
        title.setObjectName("cardTitle")
        call(title.setText, tr("logic.variables"))
        call(add.setText, tr("logic.add_variable"))
        add.clicked.connect(self.add)
        self.list.itemClicked.connect(lambda item: self.doc.select("logic", [item.data(ID)]))
        self.list.itemDoubleClicked.connect(lambda item: self.editor.view.centerOn(self.editor.view.items_by_id[item.data(ID)]))
        hint = QLabel()
        hint.setObjectName("hint")
        hint.setWordWrap(True)
        call(hint.setText, tr("logic.variables_hint"))
        for widget in (title, self.list, add, hint):
            column.addWidget(widget)
        self.setFixedWidth(250)
        doc.changed.connect(lambda section, _ids: section == "logic" and self.refresh())
        doc.loaded.connect(self.refresh)
        editor.opened.connect(lambda _key: self.refresh())

    def variables(self):
        return {i: v for i, v in self.doc.data["logic"].items() if v.get("type") == "Variable" and v.get("file", "") == self.editor.file}

    def refresh(self):
        self.list.clear()
        for item_id, v in sorted(self.variables().items(), key=lambda p: p[1]["values"].get("Name", "")):
            values = v["values"]
            row = QListWidgetItem(f"{values.get('Name', '?')}   ·   {values.get('Type', 'float')}")
            row.setData(ID, item_id)
            self.list.addItem(row)

    def add(self):
        """Новая переменная с незанятым именем — рядом с серединой графа, сразу выделена."""
        taken = {v["values"].get("Name") for v in self.variables().values()}
        name = next(f"Variable{n}" if n else "Variable" for n in range(1000) if (f"Variable{n}" if n else "Variable") not in taken)
        view = self.editor.view
        item = view.add("Variable", view.mapToScene(view.viewport().rect().center()))
        values = {**self.doc.data["logic"][item]["values"], "Name": name}
        self.doc.edit("edit.change", "logic", {item: {**self.doc.data["logic"][item], "values": values}})
        self.doc.select("logic", [item])

"""Интерфейсы «Логики» справа от графа, под переменными (её 10.12: «интерфейсы создавать непонятно как»).

Сверху — интерфейсы проекта и «＋ Интерфейс». Выбрала строку — ниже его методы: имя и какое одно значение принимает
(тот же список, что в «Свойствах»: ＋, стрелки, крестик). Галочка «Этот граф реализует» ставит в граф узел Implements
(Ctrl+Z работает), снятая — убирает его. Что такое интерфейс и как его вызывать — core/logic_interfaces.py."""
from pathlib import Path

from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QInputDialog, QLabel, QListWidget, QListWidgetItem, QPushButton, QVBoxLayout, QWidget

from ...core import logic_interfaces as faces
from ...core.logic_code import name_of
from ...core.schema import Field
from ...kit import call, tr
from ...panels.project.file_ops import free_path
from ...widgets.framed import framed
from ...widgets.list_field import ListEditor

PATH = Qt.ItemDataRole.UserRole
METHODS = Field("Methods", "list", [], item=(Field("Name", "str", "Interact"), Field("Takes", "enum", "none", options=faces.TAKES)))


class InterfacesPanel(QWidget):
    changed = pyqtSignal()          # интерфейс поменялся — его C# собран заново

    def __init__(self, doc, editor, project):
        """project — функция: папка открытого проекта или None."""
        super().__init__()
        self.doc, self.editor, self.project = doc, editor, project
        column = QVBoxLayout(self)
        column.setContentsMargins(10, 10, 10, 10)
        title, self.list, add = QLabel(), framed(QListWidget()), QPushButton()
        title.setObjectName("cardTitle")
        call(title.setText, tr("logic.interfaces"))
        call(add.setText, tr("logic.add_interface"))
        add.clicked.connect(self.add)
        self.list.setMaximumHeight(120)
        self.list.currentItemChanged.connect(lambda *_: self.show_methods())
        self.methods, self.uses = ListEditor(METHODS), QCheckBox()
        self.methods.edited.connect(self.write)
        call(self.uses.setText, tr("logic.implements"))
        self.uses.clicked.connect(self.toggle)
        hint = QLabel()
        hint.setObjectName("hint")
        hint.setWordWrap(True)
        call(hint.setText, tr("logic.interfaces_hint"))
        for widget in (title, self.list, add, self.uses, self.methods, hint):
            column.addWidget(widget)
        doc.changed.connect(lambda section, _ids: section == "logic" and self.show_methods())
        editor.opened.connect(lambda _key: self.refresh())

    def chosen(self):
        item = self.list.currentItem()
        return Path(item.data(PATH)) if item else None

    def refresh(self):
        keep = self.chosen()
        self.list.blockSignals(True)
        self.list.clear()
        root = self.project()
        faces.all_in(root)                              # обещанные методы узнают свои кружки (core/logic_ports.py)
        for path in sorted(Path(root).rglob(f"*{faces.SUFFIX}")) if root else ():
            row = QListWidgetItem(path.stem)
            row.setData(PATH, str(path))
            self.list.addItem(row)
            if keep and path == keep:
                self.list.setCurrentItem(row)
        self.list.blockSignals(False)
        if self.list.currentItem() is None and self.list.count():
            self.list.setCurrentRow(0)
        self.show_methods()

    def show_methods(self):
        path = self.chosen()
        for widget in (self.methods, self.uses):
            widget.setVisible(path is not None)
        if path is None:
            return
        self.methods.set_value(faces.load(path))
        self.uses.setEnabled(bool(self.editor.file))
        self.uses.setChecked(bool(self.marks(path.stem)))

    def marks(self, name):
        """Узлы Implements этого интерфейса в открытом графе."""
        return [i for i, n in self.doc.data["logic"].items() if n.get("type") == "Implements" and n.get("file", "") == self.editor.file
                and name_of(n.get("values", {}).get("Interface", "")) == name_of(name)]

    def add(self):
        root = self.project()
        if not root:
            return
        name, ok = QInputDialog.getText(self, str(tr("logic.interface_title")), str(tr("logic.interface_ask")), text="IInteractable")
        if not ok or not name.strip():
            return
        path = free_path(Path(root) / faces.FOLDER, name_of(name.strip()), faces.SUFFIX)
        faces.save(path, [{"Name": "Interact", "Takes": "none"}])
        faces.compile_all(root)
        self.refresh()
        self.list.setCurrentRow(next(n for n in range(self.list.count()) if self.list.item(n).data(PATH) == str(path)))
        self.changed.emit()

    def write(self, methods):
        path = self.chosen()
        if path is None:
            return
        faces.save(path, [{"Name": m.get("Name", ""), "Takes": m.get("Takes", "none")} for m in methods])
        faces.compile_all(self.project())
        self.methods.set_value(faces.load(path))
        self.changed.emit()

    def toggle(self, on):
        path = self.chosen()
        if path is None or not self.editor.file:
            return
        if not on:
            return self.doc.edit("edit.remove", "logic", {i: None for i in self.marks(path.stem)})
        view = self.editor.view
        item = view.add("Implements", view.mapToScene(20, 20))
        node = self.doc.data["logic"][item]
        self.doc.edit("edit.change", "logic", {item: {**node, "values": {**node["values"], "Interface": path.stem}}})

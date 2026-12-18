"""Интерфейсы «Логики» (её 10.12: «интерфейсы создавать непонятно как»).

Список интерфейсов проекта, методы выбранного и галочку «Этот граф реализует» показывает окно на C#
(engine/src/PG.Editor/LogicPage/InterfaceList.cs); здесь — что в них и что делают кнопки. Галочка ставит в граф узел
Implements (Ctrl+Z работает), снятая — убирает его. Что такое интерфейс и как его вызывать — core/logic/interfaces.py."""
from pathlib import Path

from PyQt6.QtCore import QObject, pyqtSignal

from ..core.free_name import free_path
from ..core.log import log
from ..core.logic import interface_rename
from ..core.logic import interfaces
from ..core.logic.names import name_of
from ..kit import tr


class LogicInterfaces(QObject):
    changed = pyqtSignal()          # список или методы поменялись: окну — перечитать

    def __init__(self, doc, editor, project):
        """project — функция: папка открытого проекта или None."""
        super().__init__(editor)
        self.doc = doc
        self.editor = editor
        self.project = project
        self.paths = []             # файлы интерфейсов проекта по алфавиту
        self.chosen = None          # выбранный в списке
        self.methods = []           # его методы: [{Name, Takes}]
        editor.opened.connect(lambda _key: self.refresh())

    # --- что показано ---------------------------------------------------------------------------------
    def refresh(self):
        """Перечитать интерфейсы проекта с диска; выбранный остаётся выбранным, если он ещё есть."""
        root = self.project()
        interfaces.all_in(root)                              # обещанные методы узнают свои кружки (core/logic/ports.py)
        self.paths = sorted(Path(root).rglob(f"*{interfaces.SUFFIX}")) if root else []
        if self.chosen not in self.paths:
            self.chosen = self.paths[0] if self.paths else None
        self._read()

    def _read(self):
        self.methods = interfaces.load(self.chosen) if self.chosen else []
        self.changed.emit()

    def choose(self, path):
        """Выбрать интерфейс в списке. False — такого нет."""
        path = Path(path)
        if path not in self.paths:
            return False
        self.chosen = path
        self._read()
        return True

    def marks(self, name):
        """Узлы Implements этого интерфейса в открытом графе."""
        file = self.editor.file
        wanted = name_of(name)
        found = []
        for item_id, node in self.doc.data["logic"].items():
            mine = node.get("type") == "Implements" and node.get("file", "") == file
            if mine and name_of(node.get("values", {}).get("Interface", "")) == wanted:
                found.append(item_id)
        return found

    def state(self):
        chosen = self.chosen
        items = [{"path": str(path), "name": path.stem} for path in self.paths]
        return {"items": items, "chosen": str(chosen) if chosen else "", "methods": self.methods, "takes": list(interfaces.TAKES),
                "uses": bool(chosen and self.marks(chosen.stem)), "can_use": bool(self.editor.file)}

    # --- кнопки ---------------------------------------------------------------------------------------
    def add(self, name):
        """Новый интерфейс с одним методом Interact; его C# собран сразу. Возвращает файл или None (нет проекта, имя пустое)."""
        root = self.project()
        if not root or not name.strip():
            return None
        path = free_path(Path(root) / interfaces.FOLDER, name_of(name.strip()), interfaces.SUFFIX)
        interfaces.save(path, [{"Name": "Interact", "Takes": "none"}])
        interfaces.compile_all(root)
        self.chosen = path
        self.refresh()
        return path

    def write(self, methods):
        """Записать методы выбранного интерфейса. Та же строка с другим именем — метод переименовали: ссылки следом."""
        path = self.chosen
        if path is None:
            return
        old = interfaces.load(path)
        new = [{"Name": method.get("Name", ""), "Takes": method.get("Takes", "none")} for method in methods]
        interfaces.save(path, new)
        interfaces.compile_all(self.project())
        if len(old) == len(new):
            for was, now in zip(old, new):
                if was["Name"] and now["Name"] and was["Name"] != now["Name"]:
                    self._follow(interface_rename.method_rule(path.stem, was["Name"], now["Name"]))
        self._read()

    def rename(self, name):
        """Переименовать выбранный интерфейс: файл, его C# и все узлы, которые его называют (core/logic/interface_rename.py).
        False — имя занято (об этом сказано в «Консоли») или переименовывать нечего."""
        path = self.chosen
        root = self.project()
        name = name.strip()
        if path is None or not root or not name or name_of(name) == path.stem:
            return False
        target = interface_rename.rename_file(root, path, name)
        if target is None:
            log.warning(str(tr("logic.interface_taken")).format(name_of(name)))
            return False
        self._follow(interface_rename.interface_rule(path.stem, target.stem))
        self.chosen = target
        self.refresh()
        if scripts := interface_rename.find_in_scripts(root, path.stem):         # свои C# правит она сама
            log.warning(str(tr("logic.interface_in_scripts")).format(path.stem, ", ".join(scripts)))
        return True

    def _follow(self, rule):
        """Ссылки — в открытых графах правкой документа (Ctrl+Z), в остальных — в их файлах."""
        items = self.doc.data["logic"]
        root = self.project()
        interfaces.all_in(root)
        if changes := interface_rename.changes_in(items, rule):
            self.doc.edit("logic.rename", "logic", changes)
        interface_rename.rewrite_files(root, {item.get("file") for item in items.values() if item.get("file")}, rule)

    def toggle(self, on):
        """Галочка «Этот граф реализует»: поставить узел Implements выбранного интерфейса или убрать его."""
        path = self.chosen
        if path is None or not self.editor.file:
            return
        if not on:
            return self.doc.edit("edit.remove", "logic", {mark: None for mark in self.marks(path.stem)})
        item = self.editor.add_here("Implements")
        node = self.doc.data["logic"][item]
        values = {**node["values"], "Interface": path.stem}
        self.doc.edit("edit.change", "logic", {item: {**node, "values": values}})

"""Свои типы «Логики»: перечисления, структуры (её 11.12, «Логика» до production, пункт 6) и данные .pgdata (её 19.12).

Список типов проекта и значения (перечисление) или поля (структура) выбранного показывает окно на C#
(engine/src/PG.Editor/LogicPage/TypeList.cs); здесь — что в них и что делают кнопки. Правка сразу пишет файл и его C#.
Что такое тип и какие у него узлы — core/logic/types.py; переменную такого типа выбирают в её поле Type."""
from pathlib import Path

from PyQt6.QtCore import QObject, pyqtSignal

from ..core.free_name import free_path
from ..core.log import log
from ..core.logic import interface_rename
from ..core.logic import type_rename
from ..core.logic import types
from ..kit import tr

FIRST = {"enum": ("State", {"kind": "enum", "values": ["Idle", "Walk"]}),
         "struct": ("Stats", {"kind": "struct", "fields": [{"Name": "Health", "Type": "float"}]}),
         "data": ("EnemyData", {"kind": "data", "fields": [{"Name": "Health", "Type": "float"}, {"Name": "Title", "Type": "Text"}]})}      # вид -> (имя для начала, с чем создаётся)


class LogicTypes(QObject):
    changed = pyqtSignal()          # список или выбранный тип поменялись: окну — перечитать

    def __init__(self, doc, editor, project):
        """doc — документ (открытые графы правятся в нём, Ctrl+Z); project — функция: папка открытого проекта или None."""
        super().__init__(editor)
        self.doc = doc
        self.project = project
        self.paths = []             # файлы типов проекта по алфавиту
        self.kinds = {}             # файл -> enum или struct
        self.chosen = None          # выбранный в списке
        self.data = None            # он сам: {kind, values} или {kind, fields}
        editor.opened.connect(lambda _key: self.refresh())

    # --- что показано ---------------------------------------------------------------------------------
    def refresh(self):
        """Перечитать типы проекта с диска; выбранный остаётся выбранным, если он ещё есть."""
        root = self.project()
        types.all_in(root)
        self.paths = sorted(Path(root).rglob(f"*{types.SUFFIX}")) if root else []
        self.kinds = {path: types.load(path)["kind"] for path in self.paths}
        if self.chosen not in self.paths:
            self.chosen = self.paths[0] if self.paths else None
        self._read()

    def _read(self):
        self.data = types.load(self.chosen) if self.chosen else None
        self.changed.emit()

    def choose(self, path):
        """Выбрать тип в списке. False — такого нет."""
        path = Path(path)
        if path not in self.paths:
            return False
        self.chosen = path
        self._read()
        return True

    def rows(self):
        """Строки выбранного типа: [{Name}] у перечисления, [{Name, Type}] у структуры."""
        if self.data is None:
            return []
        if self.data["kind"] == "enum":
            return [{"Name": value} for value in self.data["values"]]
        return self.data["fields"]

    def state(self):
        items = [{"path": str(path), "name": path.stem, "kind": self.kinds[path]} for path in self.paths]
        return {"items": items, "chosen": str(self.chosen) if self.chosen else "", "kind": self.data["kind"] if self.data else "",
                "rows": self.rows(), "member_types": self.member_types()}

    def member_types(self):
        """Из чего выбирать тип поля: у данных ещё int, префабы, списки и ссылки на другие данные."""
        if self.data and self.data["kind"] == "data":
            return [*types.DATA_MEMBER_TYPES, *types.enums(), *types.datas()]
        return [*types.MEMBER_TYPES, *types.enums()]

    # --- кнопки ---------------------------------------------------------------------------------------
    def add(self, kind, name):
        """Новое перечисление или структура с заготовкой; C# собран сразу. Возвращает файл или None (нет проекта, имя пустое)."""
        root = self.project()
        if not root or not name.strip():
            return None
        start, first = FIRST[kind]
        path = free_path(Path(root) / types.FOLDER, types.clean(name.strip(), start), types.SUFFIX)
        types.save(path, first)
        types.compile_all(root)
        self.chosen = path
        self.refresh()
        return path

    def write(self, kind, rows):
        """Записать значения или поля выбранного типа. У перечисления та же строка с другим именем — ссылки следом."""
        path = self.chosen
        if path is None:
            return
        if kind == "enum":
            data = {"kind": kind, "values": [row.get("Name", "") for row in rows]}
        else:
            data = {"kind": kind, "fields": [{"Name": row.get("Name", ""), "Type": row.get("Type", "float")} for row in rows]}
        old = types.load(path)
        types.save(path, types.load_from(data))
        types.compile_all(self.project())
        new = types.load(path)
        if kind == "enum" and len(old["values"]) == len(new["values"]):
            for was, now in zip(old["values"], new["values"]):
                if was != now:
                    self._follow(type_rename.value_rule(path.stem, was, now))
        self._read()

    def rename(self, name):
        """Переименовать выбранный тип: файл, его C#, поля других структур и все узлы, которые его называют
        (core/logic/type_rename.py). False — имя занято (об этом сказано в «Консоли») или переименовывать нечего."""
        path = self.chosen
        root = self.project()
        name = name.strip()
        if path is None or not root or not name or types.clean(name) == path.stem:
            return False
        target = type_rename.rename_file(root, path, name)
        if target is None:
            log.warning(str(tr("logic.type_taken")).format(types.clean(name)))
            return False
        self._follow(type_rename.type_rule(path.stem, target.stem))
        self.chosen = target
        self.refresh()
        if scripts := interface_rename.find_in_scripts(root, path.stem):         # свои C# правит она сама
            log.warning(str(tr("logic.interface_in_scripts")).format(path.stem, ", ".join(scripts)))
        return True

    def _follow(self, rule):
        """Ссылки — в открытых графах правкой документа (Ctrl+Z), в остальных — в их файлах."""
        items = self.doc.data["logic"]
        if changes := interface_rename.changes_in(items, rule):
            self.doc.edit("logic.rename", "logic", changes)
        interface_rename.rewrite_files(self.project(), {item.get("file") for item in items.values() if item.get("file")}, rule)

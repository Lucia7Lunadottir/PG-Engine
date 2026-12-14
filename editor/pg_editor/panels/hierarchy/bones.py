"""Скелет модели в «Иерархии», как в Unity (её 10.12): под выделенной моделью — ветка «Скелет» с её костями по родителям.
Кости — не объекты сцены: их не переименовать, не перетащить и не удалить; щелчок выбирает кость для гизмо и окна «Анимация»."""
from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import QTreeWidgetItem

from ...kit import tr

BONE = Qt.ItemDataRole.UserRole + 2         # имя кости у строки скелета; у строк объектов его нет


class BoneBranch:
    def __init__(self):
        self.entity = None
        self.bones = []
        self.chosen = None
        self.items = {}
        self.open = False

    def show(self, entity, bones, chosen):
        self.entity = entity
        self.bones = bones
        self.chosen = chosen

    def attach(self, items):
        """После перестройки дерева: ветка — последним ребёнком строки модели. items — {id объекта: строка}."""
        self.items = {}
        owner = items.get(self.entity)
        if owner is None or not self.bones:
            return
        top = QTreeWidgetItem([str(tr("hierarchy.skeleton"))])
        top.setFlags(Qt.ItemFlag.ItemIsEnabled)
        owner.addChild(top)
        rows = []
        for bone in self.bones:
            row = QTreeWidgetItem([bone["name"]])
            row.setData(0, BONE, bone["name"])
            row.setFlags(Qt.ItemFlag.ItemIsEnabled | Qt.ItemFlag.ItemIsSelectable)
            rows.append(row)
            self.items[bone["name"]] = row
        for index, bone in enumerate(self.bones):
            parent = bone.get("parent", -1)
            (rows[parent] if 0 <= parent < len(rows) else top).addChild(rows[index])
        top.setExpanded(self.open)
        for row in rows:
            row.setExpanded(True)

    def remember(self):
        """Перед перестройкой дерева: была ли ветка раскрыта."""
        tops = [r.parent() for r in self.items.values() if r.parent() is not None and r.parent().data(0, BONE) is None]
        if tops:
            self.open = tops[0].isExpanded()

    def select(self):
        """Показать выбранную кость выделенной строкой."""
        if (row := self.items.get(self.chosen)) is not None:
            row.setSelected(True)
            parent = row.parent()
            while parent is not None:
                parent.setExpanded(True)
                parent = parent.parent()
            row.treeWidget().scrollToItem(row)

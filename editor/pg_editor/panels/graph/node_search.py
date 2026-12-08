"""Поиск нод: набираешь «шум» или noise, Enter — нода на месте."""
from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import QTreeWidgetItem

from ...core import schema
from ...kit import tr
from ..inspector.add_component import NAME, AddComponentPopup


def meaning(name):
    """Что делает нода: «шум, облака»."""
    key = f"node.{name}"
    text = str(tr(key))
    return "" if text == key else text


def fitting(section, kind, is_input):
    """Ноды, к которым можно подвести провод этого типа. is_input — тянули от входа, нужен выход."""
    result = []
    for name, node in schema.GRAPHS[section].items():
        ports = node.outputs if is_input else node.inputs
        if any(schema.compatible(p, kind) if is_input else schema.compatible(kind, p) for p in ports.values()):
            result.append(name)
    return result


class NodeSearch(AddComponentPopup):
    def __init__(self, parent, section, names=None):
        self.section = section
        super().__init__(parent, list(schema.GRAPHS[section]) if names is None else names)
        self.resize(360, 420)
        self.tree.expandAll()

    def _fill(self, names):
        groups = {}
        for name in names:
            groups.setdefault(schema.GRAPHS[self.section][name].category, []).append(name)
        for category, inside in groups.items():
            top = QTreeWidgetItem(self.tree, [category])
            top.setFlags(Qt.ItemFlag.ItemIsEnabled)
            for name in sorted(inside):
                text = meaning(name)
                item = QTreeWidgetItem(top, [f"{name}   {text}" if text else name])
                item.setData(0, NAME, name)

    def _filter(self, text):
        super()._filter(text)
        if not text.strip():
            self.tree.expandAll()
        # сначала то, что так и называется: «add» — это Add, а не «ADDitive»
        wanted = text.strip().casefold()
        if wanted and (best := next((i for i in self.leaves() if i.data(0, NAME).casefold().startswith(wanted)), None)):
            self.tree.setCurrentItem(best)

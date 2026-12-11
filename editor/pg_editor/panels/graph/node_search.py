"""Поиск нод: набираешь «шум» или noise, Enter — нода на месте."""
import json
from functools import cache

from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import QTreeWidgetItem

from ...core import schema
from ...kit import ROOT, tr
from ..inspector.add_component import NAME, WORDS, AddComponentPopup


def meaning(name):
    """Что делает нода: «шум, облака»."""
    key = f"node.{name}"
    text = str(tr(key))
    return schema.LOGIC_SPECS.get(name, {}).get("tip", "") if text == key else text      # узел из кода проекта — его подсказка


@cache
def _all_meanings():
    """Подписи нод на всех языках: в русском редакторе «interface» тоже находит DoesImplementInterface (её 12.12:
    по слову «интерфейс» узел не находился). Раньше искалось только по подписи на языке редактора."""
    found = {}
    for path in sorted((ROOT / "locales").glob("*.json")):
        for key, text in json.loads(path.read_text(encoding="utf-8")).items():
            if key.startswith("node."):
                found.setdefault(key[5:], []).append(text)
    return found


def words(name, category):
    """По чему ещё ищется нода: категория и подписи на всех языках."""
    return " ".join((category, *_all_meanings().get(name, ())))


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
                item.setData(0, WORDS, words(name, category))

    def _filter(self, text):
        super()._filter(text)
        if not text.strip():
            self.tree.expandAll()
        # сначала то, что так и называется: «add» — это Add, а не «ADDitive»
        wanted = text.strip().casefold()
        if wanted and (best := next((i for i in self.leaves() if i.data(0, NAME).casefold().startswith(wanted)), None)):
            self.tree.setCurrentItem(best)

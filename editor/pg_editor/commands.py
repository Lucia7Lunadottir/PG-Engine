"""Команды меню. Новая команда = строка в списке; меню и клавиши появятся сами."""
from dataclasses import dataclass
from typing import Callable

from PyQt6.QtGui import QGuiApplication

from .core import prefabs, scene_ops as so
from .kit import tr

ANY = ("scene", "shader", "vfx", "logic")          # вкладки, где выделяют и удаляют
SCENE = ("scene",)


@dataclass(frozen=True)
class Command:
    key: str                            # ключ перевода
    run: Callable                       # (doc, section, ids)
    sections: tuple = ANY               # на каких вкладках работает
    shortcut: str = ""
    needs_selection: bool = True

    def trigger(self, doc, section):
        ids = list(doc.selection[section])
        if section in self.sections and (ids or not self.needs_selection):
            self.run(doc, section, ids)


def _copy(doc, section, ids):
    QGuiApplication.clipboard().setText(so.to_text(doc, section, ids))


def _cut(doc, section, ids):
    _copy(doc, section, ids)
    doc.delete("edit.cut", section, ids)


def _paste(doc, section, _ids):
    so.paste_text(doc, section, QGuiApplication.clipboard().text())


EDIT = (
    Command("edit.cut", _cut, shortcut="Ctrl+X"),
    Command("edit.copy", _copy, shortcut="Ctrl+C"),
    Command("edit.paste", _paste, shortcut="Ctrl+V", needs_selection=False),
    Command("edit.duplicate", lambda d, s, ids: d.duplicate("edit.duplicate", s, ids), shortcut="Ctrl+D"),
    Command("edit.delete", lambda d, s, ids: d.delete("edit.delete", s, ids), shortcut="Delete"),
    Command("edit.select_all", lambda d, s, _ids: d.select(s, list(d.data[s])), shortcut="Ctrl+A", needs_selection=False),
)

ORGANIZE = (
    Command("folder.new", lambda d, _s, ids: so.create_folder(d, str(tr("folder.name")), ids), SCENE, "Ctrl+G", False),
    Command("folder.ungroup", lambda d, _s, ids: so.ungroup(d, ids), SCENE, "Ctrl+Shift+G"),
    Command("edit.active", lambda d, _s, ids: so.toggle_active(d, ids), SCENE, "Ctrl+H"),
)

def _each_prefab(action):
    """Один раз на копию, даже если выделено несколько её частей."""
    def run(doc, _section, ids):
        roots = dict.fromkeys(instance.root for i in ids if (instance := prefabs.find(doc, i)))
        for root in roots:
            action(doc, root)
    return run


PREFAB = (
    Command("prefab.apply", _each_prefab(prefabs.apply), SCENE),
    Command("prefab.revert", _each_prefab(prefabs.revert), SCENE),
    Command("prefab.unpack", _each_prefab(prefabs.unpack), SCENE),
)

ARRANGE = (
    Command("arrange.drop", lambda d, _s, ids: so.drop_to_ground(d, ids), SCENE, "End"),
    *(Command(f"arrange.align_{a}", lambda d, _s, ids, a=a: so.align(d, ids, a), SCENE) for a in "xyz"),
    *(Command(f"arrange.distribute_{a}", lambda d, _s, ids, a=a: so.distribute(d, ids, a), SCENE) for a in "xyz"),
)

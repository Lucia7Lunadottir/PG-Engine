"""Команды меню. Новая команда = строка в списке; меню и клавиши появятся сами."""
from dataclasses import dataclass
from typing import Callable

from PyQt6.QtGui import QGuiApplication

from .core import prefabs, scene_ops, schema
from .kit import tr

# вкладки, где выделяют и удаляют: сцена и каждый раздел графов из схемы (Shader Graph, VFX Graph, «Логика», общая «Граф»).
# Список не пишется руками: 19.12 вкладку «Граф» забыли — Delete не удалял узлы диалога
ANY = ("scene", *schema.GRAPHS)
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
    QGuiApplication.clipboard().setText(scene_ops.to_text(doc, section, ids))


def _cut(doc, section, ids):
    _copy(doc, section, ids)
    doc.delete("edit.cut", section, ids)


def _paste(doc, section, _ids):
    scene_ops.paste_text(doc, section, QGuiApplication.clipboard().text())


EDIT = (
    Command("edit.cut", _cut, shortcut="Ctrl+X"),
    Command("edit.copy", _copy, shortcut="Ctrl+C"),
    Command("edit.paste", _paste, shortcut="Ctrl+V", needs_selection=False),
    Command("edit.duplicate", lambda document, section, ids: document.duplicate("edit.duplicate", section, ids), shortcut="Ctrl+D"),
    Command("edit.delete", lambda document, section, ids: document.delete("edit.delete", section, ids), shortcut="Delete"),
    Command("edit.select_all", lambda document, section, _ids: document.select(section, list(document.data[section])), shortcut="Ctrl+A", needs_selection=False),
)

ORGANIZE = (
    Command("folder.new", lambda document, _s, ids: scene_ops.create_folder(document, str(tr("folder.name")), ids), SCENE, "Ctrl+G", False),
    Command("folder.ungroup", lambda document, _s, ids: scene_ops.ungroup(document, ids), SCENE, "Ctrl+Shift+G"),
    Command("edit.active", lambda document, _s, ids: scene_ops.toggle_active(document, ids), SCENE, "Ctrl+H"),
)

def _each_prefab(action):
    """Один раз на копию, даже если выделено несколько её частей."""
    def run(doc, _section, ids):
        roots = dict.fromkeys(instance.root for item_id in ids if (instance := prefabs.find(doc, item_id)))
        for root in roots:
            action(doc, root)
    return run


PREFAB = (
    Command("prefab.apply", _each_prefab(prefabs.apply), SCENE),
    Command("prefab.revert", _each_prefab(prefabs.revert), SCENE),
    Command("prefab.unpack", _each_prefab(prefabs.unpack), SCENE),
)

ARRANGE = (
    Command("arrange.drop", lambda document, _s, ids: scene_ops.drop_to_ground(document, ids), SCENE, "End"),
    *(Command(f"arrange.align_{axis}", lambda document, _s, ids, axis=axis: scene_ops.align(document, ids, axis), SCENE) for axis in "xyz"),
    *(Command(f"arrange.distribute_{axis}", lambda document, _s, ids, axis=axis: scene_ops.distribute(document, ids, axis), SCENE) for axis in "xyz"),
)

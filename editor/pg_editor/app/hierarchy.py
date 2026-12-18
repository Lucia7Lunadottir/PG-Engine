"""Связывает окно «Иерархия» (оно на C#: engine/src/PG.Editor/Hierarchy) с редактором: что показать (объекты сцены,
значки, ветка «Скелет», подсветка), и что сделать по просьбе окна. Сами команды для окна — app/remote_hierarchy.py."""
from pathlib import Path

from PyQt6.QtCore import QObject, QSize, QTimer, pyqtSignal

from ..widgets.component_icons import COMPONENTS, _PLAIN
from ..widgets.icons import file as icon_file
from .window_place import WindowPlace

VIEW = "builtin:hierarchy"          # имя окна «Иерархия» у окон на C# (app/extension_windows.py)
ICONS = Path.home() / ".cache/pg-engine/icons"        # значки строк картинками: рисуются один раз на цвет
LIT = 1500                          # мс: сколько светится объект, на который указали
SIDE = 32                           # значок рисуется вдвое крупнее, чем показан: чёткий на плотных экранах


def working(scene, item_id):
    """Включён сам и все родители: только тогда объект есть в игре."""
    seen = set()
    while item_id in scene and item_id not in seen:
        seen.add(item_id)
        if not scene[item_id]["active"]:
            return False
        item_id = scene[item_id]["parent"]
    return True


def icon_of(entity):
    """Какой значок у объекта: (имя значка, цвет). Папка, копия префаба или первый «главный» компонент."""
    if entity["folder"]:
        return "folder", "subtext"
    if "source" in entity:
        return "prefab", "#5c9ded"
    main = next((component_name for component_name in _PLAIN if component_name in entity["components"]), "MeshRenderer")
    return COMPONENTS.get(main, ("script", "#6cbf6c"))


class HierarchyLink(QObject):
    command = pyqtSignal(object)                # команда меню (commands.py): выполнит главное окно
    focus_requested = pyqtSignal()              # двойной щелчок: показать объект в сцене
    prefab_requested = pyqtSignal()             # «Сделать префаб»
    bone_chosen = pyqtSignal(str)               # кость в ветке «Скелет»; "" — выбрали объект

    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.doc = window.doc
        self.bones = {"entity": "", "names": [], "chosen": ""}     # скелет выделенной модели (app/bone_actions.py)
        self.pointed = ""                       # объект, на который указали из «Свойств»: светится LIT мс
        self.dragged = []                       # кого последним унесли из «Иерархии» в другое окно
        self.files = {}                         # (значок, цвет) -> файл картинки
        self.host = WindowPlace()               # место в окне редактора, куда встанет окно на C#

    def _tell(self):
        """Окну «Иерархия» — перечитать, что показывать."""
        self.window.extensions.note_selection()

    # --- что показывать ------------------------------------------------------------------------------
    def icon(self, entity):
        """Файл картинки значка объекта (в цвете темы); рисуется один раз на значок и цвет.
        Раньше в имени был cacheKey() иконки Qt — новый при каждом запуске: 1,5 млн картинок, 5,9 ГБ в ~/.cache (16.12)."""
        name, color = icon_of(entity)
        if (name, color) not in self.files:
            self.files[name, color] = icon_file(name, color)
        return self.files[name, color]

    def rows(self):
        """Строки для окна: объекты в порядке сцены — имя, родитель, работает ли, папка ли, копия ли префаба, значок."""
        scene = self.doc.data["scene"]
        return [{"id": entity_id, "name": entity["name"], "parent": entity["parent"] or "", "working": working(scene, entity_id), "folder": bool(entity["folder"]),
                 "prefab": "source" in entity, "icon": self.icon(entity)} for entity_id, entity in self.doc.ordered("scene")]

    def state(self):
        """Всё, что показывает окно: строки, выделение, скелет выделенной модели, подсвеченный объект."""
        return {"rows": self.rows(), "selection": [entity_id for entity_id in self.doc.selection["scene"] if entity_id in self.doc.data["scene"]],
                "bones": self.bones, "pointed": self.pointed}

    def show_bones(self, entity, bones, chosen):
        """Скелет выделенной модели (от движка): ветка «Скелет» под ней. Окно перестраивается, если сменились кости, а не поза."""
        names = [{"name": bone["name"], "parent": bone.get("parent", -1)} for bone in bones]
        now = {"entity": entity or "", "names": names, "chosen": chosen or ""}
        if now != self.bones:
            self.bones = now
            self._tell()

    def point(self, item_id):
        """Подсветить объект на миг, не выделяя его."""
        if item_id not in self.doc.data["scene"]:
            return
        self.pointed = item_id
        self._tell()
        QTimer.singleShot(LIT, lambda: self._unpoint(item_id))

    def _unpoint(self, item_id):
        if self.pointed == item_id:
            self.pointed = ""
            self._tell()

    # --- что просит окно -----------------------------------------------------------------------------
    def select(self, ids, bone=""):
        self.doc.select("scene", [item_id for item_id in ids if item_id in self.doc.data["scene"]])
        self.bone_chosen.emit(bone)

    def carry(self, ids):
        """Строки унесли за край «Иерархии»: дальше их несёт редактор — в поле-ссылку «Свойств», в «Проект» (префаб)."""
        self.dragged = [item_id for item_id in ids if item_id in self.doc.data["scene"]]
        view = self.window.extensions.windows.views.get(VIEW)
        if view is not None and self.dragged:
            QTimer.singleShot(0, lambda: view.carry_entities(self.dragged))

"""Связывает окно «Иерархия» (оно на C#: engine/src/PG.Editor/Hierarchy) с редактором: что показать (объекты сцены,
значки, ветка «Скелет», подсветка), и что сделать по просьбе окна. Сами команды для окна — app/remote_hierarchy.py."""
from pathlib import Path

from PyQt6.QtCore import QObject, QSize, QTimer, pyqtSignal
from PyQt6.QtWidgets import QLabel, QVBoxLayout, QWidget

from ..kit import call, tr
from ..widgets.component_icons import COMPONENTS, _PLAIN
from ..widgets.icons import picture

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
    main = next((n for n in _PLAIN if n in entity["components"]), "MeshRenderer")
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
        self.host = QWidget()                   # место в окне редактора, куда встанет окно на C#
        column = QVBoxLayout(self.host)
        column.setContentsMargins(0, 0, 0, 0)
        self.waiting = QLabel()                 # пока окна на C# не запустились
        self.waiting.setObjectName("hint")
        self.waiting.setWordWrap(True)
        self.waiting.setContentsMargins(14, 12, 14, 8)
        call(self.waiting.setText, tr("hierarchy.waiting"))
        column.addWidget(self.waiting)
        column.addStretch(1)

    def take(self, view):
        """Окно на C# запустилось: поставить его на место надписи."""
        layout = self.host.layout()
        while layout.count():
            item = layout.takeAt(0)
            if item.widget() is not None:
                item.widget().hide()
        layout.addWidget(view, 1)

    def _tell(self):
        """Окну «Иерархия» — перечитать, что показывать."""
        self.window.extensions.note_selection()

    # --- что показывать ------------------------------------------------------------------------------
    def icon(self, entity):
        """Файл картинки значка объекта (в цвете темы); рисуется один раз."""
        name, color = icon_of(entity)
        shown = picture(name, color)
        key = (name, color, shown.cacheKey())
        if key not in self.files:
            ICONS.mkdir(parents=True, exist_ok=True)
            path = ICONS / f"{name}-{color.lstrip('#')}-{shown.cacheKey()}.png"
            if not path.exists():
                shown.pixmap(QSize(SIDE, SIDE)).save(str(path))
            self.files[key] = str(path)
        return self.files[key]

    def rows(self):
        """Строки для окна: объекты в порядке сцены — имя, родитель, работает ли, папка ли, копия ли префаба, значок."""
        scene = self.doc.data["scene"]
        return [{"id": i, "name": e["name"], "parent": e["parent"] or "", "working": working(scene, i), "folder": bool(e["folder"]),
                 "prefab": "source" in e, "icon": self.icon(e)} for i, e in self.doc.ordered("scene")]

    def state(self):
        """Всё, что показывает окно: строки, выделение, скелет выделенной модели, подсвеченный объект."""
        return {"rows": self.rows(), "selection": [i for i in self.doc.selection["scene"] if i in self.doc.data["scene"]],
                "bones": self.bones, "pointed": self.pointed}

    def show_bones(self, entity, bones, chosen):
        """Скелет выделенной модели (от движка): ветка «Скелет» под ней. Окно перестраивается, если сменились кости, а не поза."""
        names = [{"name": b["name"], "parent": b.get("parent", -1)} for b in bones]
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
        self.doc.select("scene", [i for i in ids if i in self.doc.data["scene"]])
        self.bone_chosen.emit(bone)

    def carry(self, ids):
        """Строки унесли за край «Иерархии»: дальше их несёт редактор — в поле-ссылку «Свойств», в «Проект» (префаб)."""
        self.dragged = [i for i in ids if i in self.doc.data["scene"]]
        view = self.window.extensions.windows.views.get(VIEW)
        if view is not None and self.dragged:
            QTimer.singleShot(0, lambda: view.carry_entities(self.dragged))

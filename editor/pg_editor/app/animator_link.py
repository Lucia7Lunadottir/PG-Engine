"""Связывает окно «Аниматор» (оно на C#: engine/src/PG.Editor/Animator) с редактором: какой контроллер открыт, какой слой
и группа показаны, что выбрано и что играет в идущей игре. Контроллер лежит в документе (раздел «controllers») — правки
отменяются Ctrl+Z. Команды для окна — app/remote_animator.py, правки — app/animator_edits.py, файлы — app/animator.py.

Раньше это была вкладка на Qt (panels/animator) — её нет с 16.12.2026; имена, за которые держится остальной редактор
(key, controller, open, show_files, show_live, set_mask и сигналы), остались прежними."""
from pathlib import Path

from PyQt6.QtCore import QObject, pyqtSignal

from ..core.anim import controller as animation_controller, controller_groups
from . import animator_shown
from .animator_edits import AnimatorEdits
from .window_place import WindowPlace


class AnimatorPlace(WindowPlace):
    """Место окна «Аниматор» во вкладке редактора."""
    section = "controllers"
    opened = pyqtSignal()               # вкладку показали

    @property
    def item_id(self):
        return None

    def showEvent(self, event):
        super().showEvent(event)
        self.opened.emit()


class AnimatorLink(QObject):
    section = "controllers"
    new_wanted = pyqtSignal()
    open_wanted = pyqtSignal(str)
    list_wanted = pyqtSignal()
    changed = pyqtSignal()              # окну — спросить заново

    def __init__(self, doc):
        self.host = AnimatorPlace()
        super().__init__(self.host)         # связка живёт столько же, сколько её место во вкладке
        self.doc = doc
        self.project = None
        self.key = ""                   # открытый контроллер: путь файла от папки проекта
        self.files = []                 # контроллеры проекта
        self.layer = 0
        self.group = ""                 # открытая группа состояний ("" — слой целиком)
        self.kind = ""                  # что выбрано: "state", "group", "transition" или ""
        self.ids = []
        self.version = 0                # растёт с каждой переменой: окно не перечитывает всё зря
        self.view = 0                   # растёт, когда показали другое поле (файл, слой, группу): окно покажет его целиком
        self.live = None                # рассказ движка о том, что играет; None — игра не идёт
        self.edits = AnimatorEdits(self)
        self.host.opened.connect(self.list_wanted.emit)
        doc.changed.connect(lambda section, ids: section == "controllers" and self.key in ids and self.refresh())

    @property
    def item_id(self):
        return None

    @property
    def controller(self):
        return self.doc.data["controllers"].get(self.key)

    @property
    def layer_data(self):
        """Показанный слой или None, если контроллер не открыт."""
        controller = self.controller
        return controller["layers"][self.layer] if controller else None

    # --- что показано ---------------------------------------------------------------------------------
    def refresh(self):
        """Контроллер поменялся (правка, отмена): слой и группа, которых больше нет, сбрасываются; окну — перечитать."""
        controller = self.controller
        self.layer = min(self.layer, len(controller["layers"]) - 1) if controller else 0
        layer = self.layer_data
        if not layer or self.group not in layer["groups"]:
            self.group = ""
        self.version += 1
        self.changed.emit()

    def _show_other(self):
        """Показали другое поле: выбранное забыто, окно покажет поле целиком."""
        self.kind = ""
        self.ids = []
        self.view += 1
        self.refresh()

    def show_files(self, keys):
        """Контроллеры проекта — для списка в шапке окна."""
        self.files = list(keys)
        self.refresh()

    def open(self, key):
        self.key = key
        self.layer = 0
        self.group = ""
        self._show_other()

    def choose_layer(self, number):
        self.layer = number
        self.group = ""
        self._show_other()

    def enter(self, group):
        """Открыть группу; "up" — выйти наружу, "" — сам слой."""
        layer = self.layer_data
        if layer:
            self.group = controller_groups.home(layer, self.group) if group == controller_groups.UP else group
            self._show_other()

    def pick(self, kind, ids):
        """В окне выбрали состояние, группу или стрелку (её переходы)."""
        ids = [item_id for item_id in ids if item_id not in animator_shown.FIXED]
        self.kind = kind if ids else ""
        self.ids = ids
        self.refresh()

    def state(self):
        """Всё, что показывает окно."""
        controller = self.controller
        layer = self.layer_data
        answer = {"version": self.version, "view": self.view, "key": self.key, "files": [[key, Path(key).stem] for key in self.files],
                  "open": bool(controller), "layer": self.layer, "group": self.group, "scripts": animator_shown.scripts()}
        if not controller:
            return {**answer, "layers": [], "parameters": [], "nodes": [], "arrows": [], "path": [], "side": {"kind": ""}}
        nodes = animator_shown.nodes(layer, self.group)
        layers = [{"name": one["name"], "weight": one["weight"], "masked": one["mask"] is not None} for one in controller["layers"]]
        return {**answer, "layers": layers, "parameters": controller["parameters"], "nodes": nodes,
                "arrows": animator_shown.arrows(layer, self.group, {node["id"] for node in nodes}), "path": animator_shown.path(layer, self.group),
                "side": animator_shown.side(controller, layer, self.kind, self.ids)}

    # --- записать -------------------------------------------------------------------------------------
    def write(self, controller, merge=None):
        if controller and self.controller:
            self.doc.edit("animator.edit", "controllers", {self.key: controller}, ("animator", self.key, merge) if merge else None)

    def write_layer(self, layer, merge=None):
        if self.controller:
            self.write(animation_controller.with_layer(self.controller, self.layer, layer), merge)

    def set_mask(self, number, mask):
        """Какие кости двигает слой: список или None — все."""
        self.edits.change_layer(number, {"mask": mask})

    # --- идущая игра ----------------------------------------------------------------------------------
    def show_live(self, message):
        """Движок рассказал, что делает аниматор в идущей игре."""
        self.live = message
        self.changed.emit()

    def stop_live(self):
        self.live = None
        self.refresh()

    def live_state(self):
        """Что играет сейчас: полоски на плашках, живые стрелки и значения параметров. Это дёшево — окно спрашивает часто."""
        answer = {"version": self.version, "on": False, "bars": {}, "arrows": [], "values": []}
        layer = self.layer_data
        message = self.live
        if not layer or not message or self.layer >= len(message["layers"]):
            return answer
        bars, lit = animator_shown.live(layer, self.group, message["layers"][self.layer])
        return {**answer, "on": True, "bars": bars, "arrows": lit, "values": list(message["values"])}

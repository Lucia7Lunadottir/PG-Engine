"""Связывает окно «Аниматор» (оно на C#: engine/src/PG.Editor/Animators) с редактором. Контроллер — граф «Аниматор» на общем
API графов (её 20.12: «разные окна, но внутри общее API»): узлы и провода лежат в разделе документа "animator", как узлы
Shader Graph в "shader", поле правится общими командами graph_* (app/remote_graphs.py), слои — общие (@layer).
Сверх общего здесь: список контроллеров проекта, плашки уровня по-своему (app/animator_shown.py), панели слева и справа
и что играет в идущей игре. Команды панелей — app/remote_animator.py, правки — app/animator_edits.py,
файлы — app/animator.py (core/assets/controller_files.py)."""
from pathlib import Path

from PyQt6.QtCore import pyqtSignal

from ..core import graph_settings
from ..core.document import new_id
from . import animator_shown
from .animator_edits import AnimatorEdits, fixed
from .graph_link import GraphLink, GraphPlace

SECTION = "animator"


class AnimatorPlace(GraphPlace):
    """Место окна «Аниматор» во вкладке редактора."""
    opened = pyqtSignal()               # вкладку показали

    def showEvent(self, event):
        super().showEvent(event)
        self.opened.emit()


class AnimatorLink(GraphLink):
    place = AnimatorPlace
    new_wanted = pyqtSignal()
    open_wanted = pyqtSignal(str)
    list_wanted = pyqtSignal()

    def __init__(self, doc):
        super().__init__(doc, SECTION)
        self.project = None
        self.files = []                 # контроллеры проекта
        self.view = 0                   # растёт, когда показали другое поле (файл, слой, группу): окно покажет его целиком
        self.live = None                # рассказ движка о том, что играет; None — игра не идёт
        self.live_cache = (-1, False, 0, {}, [])     # (версия, открыт ли, номер слоя, записи, стрелки) — для «что играет»
        self.edits = AnimatorEdits(self)
        self.host.opened.connect(self.list_wanted.emit)

    @property
    def key(self):
        """Открытый контроллер: путь файла от папки проекта (прежнее имя: за него держатся команды и тесты)."""
        return self.file

    @property
    def is_open(self):
        return bool(self.file) and bool(self.shown.settings(self.file))

    def records(self):
        """Узлы и провода открытого слоя (провод — слоя, из чьего узла он выходит)."""
        found = self.shown.records(self.file, self.layer)
        return {key: record for key, record in found.items() if record["type"] != "link" or record["from"][0] in found}

    def layer_record(self):
        return self.shown.settings(self.file).get(self.layer)

    def layer_number(self):
        ids = [layer_key for layer_key, _layer in graph_settings.layers_of(self.shown.settings(self.file))]
        return ids.index(self.layer) if self.layer in ids else 0

    # --- что показано ---------------------------------------------------------------------------------
    def refresh(self):
        """Поменялось: слой или группу удалили (или отменили их создание) — первый слой, верхний уровень."""
        settings = self.shown.settings(self.file)
        layers = graph_settings.layers_of(settings)
        if layers and self.layer not in settings:
            self.layer = layers[0][0]
            self.inside = ""
        if self.inside and self.inside not in self.shown.records(self.file):
            self.inside = ""
        super().refresh()

    def _show_other(self):
        """Показали другое поле: выбранное забыто, окно покажет поле целиком."""
        self.doc.select(SECTION, [])
        self.view += 1
        self.refresh()

    def show_files(self, keys):
        """Контроллеры проекта — для списка в шапке окна."""
        self.files = list(keys)
        self.refresh()

    def open_file(self, key):
        super().open_file(key)
        layers = graph_settings.layers_of(self.shown.settings(key))
        self.layer = layers[0][0] if layers else ""
        self._show_other()

    def open_layer(self, layer):
        opened = super().open_layer(layer)
        if opened:
            self.doc.select(SECTION, [])
            self._show_other()
        return opened

    def enter(self, group):
        """Открыть группу; "up" — выйти на уровень выше, "" — сам слой."""
        if group == animator_shown.UP:
            records = self.records()
            group = records.get(self.inside, {}).get("group", "")
        entered = super().enter(group)
        if entered:
            self._show_other()
        return entered

    def select(self, ids, touch=False):
        """Entry, Any State и Exit не выделяются: их не удалить."""
        records = self.records()
        super().select([item_id for item_id in ids if item_id in records and not fixed(records[item_id])], touch)

    def remove(self, ids):
        """Entry, Any State и Exit не удаляются."""
        records = self.records()
        super().remove([item_id for item_id in ids if item_id in records and not fixed(records[item_id])])

    def add_layer(self):
        """Новый слой — сразу со своими Entry, Any State и Exit."""
        layer = super().add_layer()
        if layer:
            mark = {"file": self.file, "layer": layer}
            specials = {new_id(): {"type": kind, "x": x, "y": 0.0, "values": {}, **mark} for kind, x in (("Entry", -240.0), ("AnyState", -240.0), ("Exit", 240.0))}
            specials = {key: {**record, "y": 60.0 if record["type"] == "AnyState" else 0.0} for key, record in specials.items()}
            self.doc.edit("graph.add_layer", SECTION, specials)
            self._show_other()
        return layer

    def panels(self):
        """Всё, что показывает окно, кроме самого поля: контроллеры, слои, параметры, путь, плашки и стрелки, выбранное."""
        answer = {"version": self.version, "view": self.view, "key": self.file, "files": [[key, Path(key).stem] for key in self.files],
                  "open": self.is_open, "scripts": animator_shown.scripts(), "group": self.inside}
        if not self.is_open:
            return {**answer, "layer": "", "number": 0, "layers": [], "parameters": [], "nodes": [], "arrows": [], "path": [], "side": {"kind": ""}}
        settings = self.shown.settings(self.file)
        records = self.records()
        layer = self.layer_record()
        nodes = animator_shown.boxes(records, layer, self.inside)
        arrows = animator_shown.arrows(records, self.inside, {node["id"] for node in nodes})
        return {**answer, "layer": self.layer, "number": self.layer_number(), "layers": animator_shown.layers(settings),
                "parameters": animator_shown.parameters(settings), "nodes": nodes, "arrows": arrows,
                "path": animator_shown.path(records, layer, self.inside),
                "selection": [item_id for item_id in self.doc.selection[SECTION] if item_id in records],
                "side": animator_shown.side(records, settings, self.doc.selection[SECTION])}

    def set_mask(self, layer, mask):
        """Какие кости двигает слой: список или None — все."""
        self.edits.change_layer(layer, {"mask": mask})

    def mask(self, layer):
        record = self.shown.settings(self.file).get(layer)
        if record is None:
            return None
        return list(record["values"].get("Mask", [])) if record["values"].get("Masked") else None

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
        message = self.live
        if not message:
            return answer
        is_open, number, records, shown_arrows = self._live_field()
        if not is_open or number >= len(message["layers"]):
            return answer
        bars, lit = animator_shown.live(records, self.inside, message["layers"][number], shown_arrows)
        return {**answer, "on": True, "bars": bars, "arrows": lit, "values": list(message["values"])}

    def _live_field(self):
        """Записи и стрелки открытого уровня для «что играет»: игра рассказывает много раз в секунду, а поле между
        правками то же — собираются заново, только когда выросла версия (правка, другой слой или группа)."""
        if self.live_cache[0] != self.version:
            records = self.records() if self.is_open else {}
            nodes = animator_shown.boxes(records, self.layer_record(), self.inside) if records else []
            shown_arrows = animator_shown.arrows(records, self.inside, {node["id"] for node in nodes})
            self.live_cache = (self.version, self.is_open, self.layer_number(), records, shown_arrows)
        return self.live_cache[1:]


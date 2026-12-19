"""Связывает окно графа (оно на C#: engine/src/PG.Editor/Graphs) с редактором. Один класс на три вкладки: Shader Graph,
VFX Graph и граф «Логики» — узлы у них разные (schema.GRAPHS), а поле одно.

Раньше это была вкладка на Qt (panels/graph) — её нет с 15.12.2026; имена, за которые держится остальной редактор
(file, open_file, opened, previews, touched), остались прежними. Команды для окна — app/remote_graphs.py."""
from PyQt6.QtCore import QObject, pyqtSignal

from ..core import graph_groups, graph_kinds, graph_settings, schema
from ..core.document import new_id
from .graph_edits import GraphEdits
from .graph_previews import GraphPreviews
from .graph_shown import GraphShown
from .window_place import WindowPlace


class GraphPlace(WindowPlace):
    """Место окна графа во вкладке редактора. section — чей раздел документа выделять, копировать и удалять с этой вкладки."""

    def __init__(self, section):
        super().__init__()
        self.section = section


class GraphMarks:
    """Отметки поверх узлов и проводов, которых нет в файле графа: ошибка сборки, точка остановки, значения при остановке,
    вспышка «узел сработал в игре», просьба показать узел. Их ставят сборка и отладчик «Логики»."""

    def __init__(self):
        self.problems = {}          # id узла -> текст ошибки сборки
        self.breaks = set()         # узлы с точкой остановки
        self.values = {}            # id узла -> {вход: значение}: игра остановилась на нём
        self.wires = {}             # id провода -> что по нему течёт
        self.flashed = []           # узлы, сработавшие в игре с прошлого раза
        self.active = []            # узлы, которые горят, пока идёт игра: текущее состояние «Поведения» (app/behaviour_watch.py)
        self.flashes = 0            # номер вспышки: окно вспыхивает, когда он вырос
        self.centre = ""            # узел, который просили показать
        self.centres = 0

    def state(self):
        return {"problems": self.problems, "breaks": sorted(self.breaks), "values": self.values, "wires": self.wires,
                "flashed": self.flashed, "flashes": self.flashes, "centre": self.centre, "centres": self.centres, "active": self.active}


class GraphLink(QObject):
    opened = pyqtSignal(str)            # показали граф из файла (панели «Логики» обновляются)
    touched = pyqtSignal()              # щёлкнули по узлу, возможно уже выделенному: показать его в «Свойствах»
    break_wanted = pyqtSignal(list)     # F9 на выделенных узлах: точка остановки (app/logic_debugger.py)
    changed = pyqtSignal()              # окну — перечитать поле
    marked = pyqtSignal()               # окну — перечитать только отметки (это дёшево: вспышки идут несколько раз в секунду)

    place = GraphPlace                  # место во вкладке; у «Аниматора» — своё (app/animator_link.py)

    def __init__(self, doc, section):
        self.host = self.place(section)
        super().__init__(self.host)         # связка живёт столько же, сколько её место во вкладке
        self.doc = doc
        self.section = section
        self.file = ""
        self.inside = ""                # открытая группа узлов (core/graph_groups.py); пусто — верхний уровень
        self.layer = ""                 # открытый слой (core/graph_settings.py); пусто — у графа нет слоёв
        self.version = 0                # растёт с каждой переменой поля: окно не перечитывает поле зря
        self.middle = (0.0, 0.0)        # середина видимой части поля — туда встают узлы из боковых панелей
        self.marks = GraphMarks()
        self.shown = GraphShown(doc, section)
        self.edits = GraphEdits(doc, section, lambda: self.file, lambda: self.previews.pictures if self.previews else (), lambda: self.inside,
                                lambda: self.layer)
        self.previews = GraphPreviews(self, self.shown, lambda: self.file, self.host.isVisible) if section == "shader" else None
        if self.previews:
            self.previews.changed.connect(self.refresh)
        doc.changed.connect(lambda changed, _ids: changed == section and self.refresh())
        doc.selected.connect(lambda chosen: chosen == section and self.refresh())
        doc.loaded.connect(self.refresh)

    # --- что показано ---------------------------------------------------------------------------------
    def refresh(self):
        """Поле поменялось: сказать окну."""
        self.version += 1
        self.changed.emit()

    def state(self):
        """Всё, что показывает окно: файл, узлы, провода, выделенное."""
        pictures = self.previews.pictures if self.previews else {}
        settings = self.shown.settings(self.file)
        layers = graph_settings.layers_of(settings)
        if layers and self.layer not in settings:
            self.layer = layers[0][0]       # слой удалили (или файл только открыли) — первый
        records = self.shown.records(self.file, self.layer)
        if self.inside not in records:
            self.inside = ""                # группу удалили или отменили её создание — на верх
        path = [{"id": group, "title": GraphShown.title(records[group], schema.GRAPHS[self.section].get(records[group]["type"]))}
                for group in graph_groups.path(records, self.inside)]
        return {"version": self.version, "file": self.file, "title": self.file.rpartition("/")[2], "frames": self.can_frame(),
                "groups": bool(graph_groups.group_type(self.section, self.file)), "path": path,
                "settings": bool(graph_settings.settings_of(settings)), "layer": self.layer,
                "layers": [{"id": layer_key, "name": layer["values"].get("Name", "")} for layer_key, layer in layers],
                "previews": self.previews.on if self.previews else None, **self.shown.state(self.file, pictures, self.inside, self.layer)}

    def open_layer(self, layer):
        """Открыть слой (вкладка слоя над полем). False — такого слоя нет."""
        settings = self.shown.settings(self.file)
        if settings.get(layer, {}).get("type") != graph_settings.LAYER:
            return False
        self.layer = layer
        self.inside = ""
        self.select_settings(layer)
        self.refresh()
        return True

    def add_layer(self):
        """Новый слой в конце и сразу открыт; его имя и поля — в «Свойствах». Возвращает id; пусто — слоёв у вида нет."""
        layer_type = graph_settings.layer_type(self.file)
        if layer_type is None:
            return ""
        layers = graph_settings.layers_of(self.shown.settings(self.file))
        names = {layer["values"].get("Name", "") for _key, layer in layers}
        number = len(layers) + 1
        while f"Layer {number}" in names:
            number += 1
        layer_id = new_id()
        values = schema.fill({"Name": f"Layer {number}"}, layer_type.fields)
        record = {"type": graph_settings.LAYER, "order": max((layer.get("order", 0) for _key, layer in layers), default=-1) + 1, "values": values}
        if self.file:
            record["file"] = self.file
        self.doc.edit("graph.add_layer", self.section, {layer_id: record})
        self.open_layer(layer_id)
        return layer_id

    def select_settings(self, record_id=""):
        """Показать в «Свойствах» поля графа (щелчок по имени файла) или слоя; пусто — поля графа. False — их нет."""
        settings = self.shown.settings(self.file)
        record_id = record_id or graph_settings.settings_of(settings)
        if record_id not in settings:
            return False
        self.doc.select(self.section, [record_id])
        self.touched.emit()
        return True

    def enter(self, group):
        """Открыть группу узлов (двойной щелчок по ней или шаг пути сверху); пусто — верхний уровень."""
        records = self.shown.records(self.file)
        if group and (group not in records or schema.GRAPHS[self.section].get(records[group]["type"]) is None
                      or schema.GRAPHS[self.section][records[group]["type"]].look != graph_groups.LOOK):
            return False
        self.inside = group
        self.doc.select(self.section, [])
        self.refresh()
        return True

    def connect(self, source, output, target, inp):
        """Провод из окна: кружок группы ведёт к узлу внутри неё (кружки группы — по тому, что видно сейчас)."""
        self.shown.state(self.file, {}, self.inside)
        source, output = self.shown.resolve(source, output, False)
        target, inp = self.shown.resolve(target, inp, True)
        return self.edits.connect(source, output, target, inp)

    def can_frame(self):
        """Есть ли в этом графе рамки-комментарии (клавиша C)."""
        from ..core import schema
        return "Comment" in schema.GRAPHS[self.section]

    def nodes(self):
        """Узлы открытого файла (без проводов): {id: запись}."""
        return {record_key: record for record_key, record in self.shown.records(self.file).items() if record["type"] != "link"}

    def open_file(self, key):
        """Показать граф из файла; пусто — тот, что внутри сцены."""
        self.file = key
        self.inside = ""
        self.layer = ""
        if self.previews:
            self.previews.soon()
        if nodes := self.nodes():
            self.show_node(next(iter(nodes)))
        self.refresh()
        self.opened.emit(key)

    # --- отметки --------------------------------------------------------------------------------------
    def mark(self):
        """Отметки поменялись: сказать окну."""
        self.marked.emit()

    def show_node(self, item_id):
        """Подвинуть поле так, чтобы узел оказался посередине."""
        self.marks.centre = item_id
        self.marks.centres += 1
        self.mark()

    def set_active(self, ids):
        """Эти узлы горят, пока не скажут другое (текущее состояние «Поведения» в идущей игре)."""
        if ids != self.marks.active:
            self.marks.active = list(ids)
            self.mark()

    def flash(self, ids):
        """Эти узлы только что сработали в игре: вспыхнуть и погаснуть за полсекунды (гасит само окно)."""
        self.marks.flashed = [item_id for item_id in ids if item_id in self.doc.data[self.section]]
        if self.marks.flashed:
            self.marks.flashes += 1
            self.mark()

    # --- что сделали в окне ---------------------------------------------------------------------------
    def select(self, ids, touch=False):
        """Выделили узлы и провода. touch — щелчком по узлу или проводу: показать его в «Свойствах»
        (провод — только если у него есть поля, WireFields: иначе «Свойства» остались бы пустыми)."""
        known = self.shown.records(self.file)
        chosen = [item_id for item_id in ids if item_id in known]
        if chosen != self.doc.selection[self.section]:
            self.doc.select(self.section, chosen)
        plain_wires = all(known[item_id]["type"] == "link" and graph_kinds.wire_type(self.section, known[item_id], known) is None for item_id in chosen)
        if touch and chosen and not plain_wires:
            self.touched.emit()

    def remove(self, ids):
        """Удалить узлы и провода открытого файла вместе с зависимыми (провода узла, содержимое группы) — одной отменой."""
        known = self.shown.records(self.file)
        chosen = [item_id for item_id in ids if item_id in known]
        if chosen:
            self.doc.delete("edit.delete", self.section, chosen)

    def add_here(self, kind):
        """Новый узел посередине видимой части поля (кнопки боковых панелей «Логики»). Возвращает его id."""
        return self.edits.add(kind, *self.middle)

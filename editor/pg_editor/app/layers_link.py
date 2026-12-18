"""Связывает окно «Слои и теги» (оно на C#: engine/src/PG.Editor/Layers) с редактором: что в списках и кто с кем сталкивается.
Слои и теги лежат в файле проекта Layers.pglayers (core/layers.py) и записываются сразу, как и раньше: это настройка проекта,
а не правка сцены, Ctrl+Z её не отменяет. Команды для окна — app/remote_layers.py."""
from PyQt6.QtCore import QObject, pyqtSignal

from ..core import layers

KINDS = ("layers", "tags")


class LayersLink(QObject):
    changed = pyqtSignal()                  # окну — перечитать; «Свойствам» — обновить список слоёв и тегов

    def __init__(self, workspace):
        super().__init__(workspace)
        self.workspace = workspace
        workspace.project_opened.connect(lambda _folder: self.changed.emit())

    @property
    def project(self):
        return self.workspace.project

    @property
    def data(self):
        """Слои и теги проекта, как в файле; проекта нет — пусто."""
        return layers.load(self.project) if self.project else layers.empty()

    def state(self):
        """Всё, что показывает окно: списки (встроенный слой отдельно — его не убрать) и пары, которые не сталкиваются."""
        data = self.data
        return {"project": bool(self.project), "fixed": [layers.USUAL], "layers": list(data["layers"]), "tags": list(data["tags"]),
                "ignore": [list(pair) for pair in data["ignore"]]}

    def use(self, data):
        """Записать в файл проекта (и код GameLayers.g.cs) и сказать всем."""
        layers.save(self.project, data)
        self.changed.emit()

    def add(self, kind, name):
        """Новый слой или тег. False — имя не годится: оно станет словом в C#, повторять нельзя; слоёв не больше layers.MOST."""
        data = self.data
        if not self.project or not layers.valid_name(name, data[kind]) or (kind == "layers" and len(data[kind]) >= layers.MOST):
            return False
        self.use({**data, kind: [*data[kind], name]})
        return True

    def remove(self, kind, name):
        """Убрать слой (вместе с его строками в таблице столкновений) или тег."""
        data = self.data
        if not self.project or name not in data[kind]:
            return False
        self.use(layers.remove_layer(data, name) if kind == "layers" else {**data, "tags": [tag for tag in data["tags"] if tag != name]})
        return True

    def set_collides(self, first_layer, second_layer, on):
        """Сталкиваются ли два слоя."""
        data = self.data
        known = layers.all_layers(data)
        if not self.project or first_layer not in known or second_layer not in known:
            return False
        self.use(layers.set_collides(data, first_layer, second_layer, bool(on)))
        return True

"""Превью нод Shader Graph: когда их пересчитать и показывать ли."""
from time import monotonic

from PyQt6.QtCore import QObject, QSettings, QTimer
from PyQt6.QtWidgets import QCheckBox

from ...core.assets import graph_preview
from ...kit import call, tr

KEY = "graph/previews"
# мс: после правки; между кадрами, если в графе есть время
SOON = 60
TICK = 100
MOVING = {"Time", "Tiling"}


class Previews(QObject):
    def __init__(self, view):
        super().__init__(view)
        self.view = view
        self.project = None
        self.textures = graph_preview.Textures()
        self.settings = QSettings("PG Engine", "Editor")
        self.on = self.settings.value(KEY, True, type=bool)
        self.born = monotonic()
        self.later = QTimer(self)
        self.later.setSingleShot(True)
        self.later.timeout.connect(self.refresh)
        view.doc.changed.connect(lambda section, _ids: section == view.section and self.soon())
        view.doc.loaded.connect(self.soon)

    def soon(self):
        if not self.later.isActive():
            self.later.start(SOON)

    def turn(self, on):
        self.on = on
        self.settings.setValue(KEY, on)
        self.refresh()

    def refresh(self):
        nodes = self.view.nodes()
        if not self.on:
            for node in nodes.values():
                node.show_picture(None)
            return
        records = {i: v for i, v in self.view.doc.data[self.view.section].items() if self.view.shows(v)}
        graph = graph_preview.GraphPreview(records, self.project, self.textures, time=monotonic() - self.born)
        for item_id, node in nodes.items():
            if item_id in graph.nodes:
                node.show_picture(graph.image(item_id))
        if self.view.isVisible() and any(v["type"] in MOVING for v in records.values()):
            self.later.start(TICK)


class PreviewButton(QCheckBox):
    def __init__(self, previews):
        super().__init__()
        call(self.setText, tr("graph.previews"))
        self.setChecked(previews.on)
        self.toggled.connect(previews.turn)

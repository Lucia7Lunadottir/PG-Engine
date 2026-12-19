"""Связывает новые и переименованные файлы с остальным редактором."""
from pathlib import Path

from PyQt6.QtCore import QObject

from . import unity
from .component_renames import ComponentRenames
from .logic import LogicLink
from .timeline import TimelineLink


class FileLinks(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.timelines = TimelineLink(window)
        self.logic = LogicLink(window)
        self.components = ComponentRenames(window)        # после LogicLink: ключи графов уже новые
        window.files.material_requested.connect(window.assets.new_material)
        window.files.data_requested.connect(window.assets.new_data)
        window.files.open_unity.connect(lambda path: unity.bring(window.workspace.project, path, Path(path).parent))
        window.assets.made.connect(window.files.rename)         # новый файл сразу ждёт имени
        for graphs, opened, wanted in ((window.shaders, window.files.open_shader, window.files.shader_requested), (window.effects, window.files.open_vfx, window.files.vfx_requested)):
            opened.connect(graphs.open)
            wanted.connect(graphs.new)
            graphs.made.connect(window.files.rename)
            window.renames.moved_file.connect(graphs.renamed)
        window.files.open_graph.connect(window.own_graphs.open)                   # свои виды графов: вкладка «Граф»
        window.files.graph_requested.connect(window.own_graphs.new)
        window.own_graphs.made.connect(window.files.rename)
        window.renames.moved_file.connect(window.own_graphs.renamed)
        window.renames.moved_file.connect(window.animators.renamed)              # открытые контроллеры едут за файлом

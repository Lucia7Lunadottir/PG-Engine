"""Файлы своих видов графов ([GraphKind] на C#, core/graph_kinds.py): {"format", "kind": вид, "nodes": {id: узел или провод}}.

В файле имя узла — как класс C# (Line), в документе — «Вид.Узел» (DialogueGraph.Line): узлы всех видов живут в одном
разделе. Читает и пишет один объект на все виды — вид узнаётся по расширению файла."""
import json
from pathlib import Path

from .. import graph_kinds, graph_settings
from ..document import new_id
from ..sections import SECTIONS
from .graph_files import by_file, with_file  # noqa: F401 — тот же порядок записей, что у Shader Graph и VFX
from ..document import write_file

FORMAT = 1


class KindGraphFiles:
    """То же, что модули shader_files и vfx_files для app/graphs.py, но для всех своих видов сразу."""
    SECTION = graph_kinds.SECTION
    by_file = staticmethod(by_file)
    with_file = staticmethod(with_file)

    @staticmethod
    def kind_of(path):
        kind = graph_kinds.by_suffix(Path(path).suffix)
        if kind is None:
            raise ValueError(f"{Path(path).name}: no graph kind with this file type")
        return kind

    def load(self, path):
        """Узлы файла с именами «Вид.Узел». ValueError, если файл испорчен или вид неизвестен."""
        kind = self.kind_of(path)
        try:
            raw = json.loads(Path(path).read_text(encoding="utf-8"))
            nodes = raw["nodes"]
            for node in nodes.values():
                if node["type"] != "link":
                    node["type"] = graph_kinds.qualified(kind.name, node["type"])
            nodes.update(graph_settings.from_file(raw, kind.name, new_id))           # поля графа и слои — служебными записями
            graph_settings.put_in_first_layer(nodes)
            SECTIONS[self.SECTION].repair(nodes)
        except (KeyError, TypeError, AttributeError, IndexError) as error:
            raise ValueError(f"bad graph: {error!r}") from error
        return nodes

    def save(self, path, nodes):
        kind = self.kind_of(path)
        plain = {}
        for node_key, node in nodes.items():
            if graph_settings.is_service(node):
                continue
            plain[node_key] = node if node["type"] == "link" else {**node, "type": graph_kinds.split(node["type"])[1]}
        write_file(path, {"format": FORMAT, "kind": kind.name, **graph_settings.to_file(nodes), "nodes": plain})

    @staticmethod
    def starter():
        """Новый граф — пустое поле: узлы ставятся пробелом."""
        return {}

    @staticmethod
    def learn(_key, _nodes):
        """Свои графы ничего не отдают другим (полей материалу, как шейдер, у них нет)."""
        return False

    @staticmethod
    def forget():
        pass

    @staticmethod
    def stores():
        return ()


FILES = KindGraphFiles()

"""Процесс движка, который повторяет за документом: сцена, материалы, папка проекта."""
from pathlib import Path

from ..core import audio_mixer, layers, project_settings, shader_files
from ..core.input_model import ordered
from .process import HOST, EngineProcess


class SceneSync(EngineProcess):
    def __init__(self, doc, project=None, host=HOST, program="dotnet", arguments=()):
        super().__init__(host, program, arguments)
        self.doc, self.project, self.pending = doc, project, set()
        doc.changed.connect(self._changed)
        doc.loaded.connect(self._reset)

    def started(self):
        self._reset()

    def open_project(self, folder):
        self.project = str(folder)
        self._reset()

    def refresh_files(self):
        """Файлы могли пересохранить в Blender или другой программе."""
        self.send(type="refresh")

    def _reset(self):
        self.pending.clear()
        self.send(type="reset", scene=Path(self.doc.path).stem if self.doc.path else "", actions=self._actions(), entities=self.doc.data["scene"], materials=self.doc.data["materials"], models=self.doc.data["models"], clips=self.doc.data["clips"], controllers=self.doc.data["controllers"],
                  ui=self.doc.data["ui"], mixer=audio_mixer.as_list(self.doc.data["mixer"]),
                  settings=project_settings.load(self.project),
                  shaders=shader_files.by_file(self.doc.data["shader"]),
                  prefabs=self.doc.data["prefabs"], data=self.doc.data["data"], layers=layers.load(self.project),
                  **({"project": self.project} if self.project else {}))

    def flush(self):
        """Отправить накопленные правки сцены."""
        if self.pending and self.alive:
            ids, self.pending = self.pending, set()
            self.send(type="change", entities={i: self.doc.data["scene"].get(i) for i in ids})

    def request(self, **view):
        self.flush()
        super().request(**view)

    def _actions(self):
        return ordered(self.doc.data["input"])

    def _changed(self, section, ids):
        items = {i: self.doc.data[section].get(i) for i in ids}
        if section == "scene":
            self.pending |= ids             # отправим разом перед кадром: мышь двигается чаще, чем рисуются кадры
        elif section == "input":
            self.send(type="actions", actions=self._actions())
        elif section == "prefabs":
            self.send(type="prefabs", prefabs=items)
        elif section == "data":
            self.send(type="prefabs", data={i: v for i, v in items.items() if v})
        elif section == "models":
            self.send(type="models", models={i: v for i, v in items.items() if v})
        elif section == "controllers":
            self.send(type="controllers", controllers={i: v for i, v in items.items() if v})
        elif section == "clips":
            self.send(type="clips", clips={i: v for i, v in items.items() if v})
        elif section == "mixer":
            self.send(type="mixer", groups=audio_mixer.as_list(self.doc.data["mixer"]))
        elif section == "ui":
            self.send(type="ui", ui=self.doc.data["ui"])
        elif section == "shader":
            self.send(type="shaders", shaders=shader_files.by_file(self.doc.data["shader"]))
        elif section == "materials":
            self.send(type="materials", materials={i: v for i, v in items.items() if v})

    def stop(self):
        if not self.closing:
            self.doc.changed.disconnect(self._changed)
            self.doc.loaded.disconnect(self._reset)
        super().stop()

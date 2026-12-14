"""Процесс движка, который повторяет за документом: сцена, материалы, папка проекта."""
from pathlib import Path

from ..core import audio_mixer, layers, project_settings
from ..core.assets import graph_files
from ..core.land import land_splines
from ..core.input.input_model import ordered
from .process import HOST, EngineProcess


def whole(doc, project):
    """Всё, что движку надо знать о сцене. То же самое кладётся в собранную игру."""
    data = doc.data
    found = land_splines.splines(data["scene"])
    entities = {i: land_splines.with_splines(data["scene"], i, e, found) for i, e in data["scene"].items()} if found else data["scene"]
    return {"scene": Path(doc.path).stem if doc.path else "", "actions": ordered(data["input"]), "entities": entities, "materials": data["materials"], "models": data["models"], "textures": data["textures"],
            "clips": data["clips"], "controllers": data["controllers"], "language": doc.language, "mixer": audio_mixer.as_list(data["mixer"]), "settings": project_settings.load(project),
            "shaders": graph_files.by_file(data["shader"]), "vfx": graph_files.by_file(data["vfx"]), "prefabs": data["prefabs"], "data": data["data"], "layers": layers.load(project)}


class SceneSync(EngineProcess):
    def __init__(self, doc, project=None, host=HOST, program="dotnet", arguments=()):
        super().__init__(host, program, arguments)
        self.doc = doc
        self.project = project
        self.pending = set()
        self.clips = set()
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
        self.send(type="reset", **whole(self.doc, self.project), **({"project": self.project} if self.project else {}))

    def send(self, **message):
        """Правки клипа копятся (клип в 400 КБ на каждое движение мыши отправлять незачем), но уходят раньше любого
        другого сообщения: просьба показать позу или кости всегда видит свежий клип."""
        if self.clips and message.get("type") != "clips":
            self._send_clips()
        super().send(**message)

    def _send_clips(self):
        if self.clips and self.alive:
            ids, self.clips = self.clips, set()
            self.send(type="clips", clips={i: v for i in ids if (v := self.doc.data["clips"].get(i))})

    def flush(self):
        """Отправить накопленные правки сцены и клипов."""
        self._send_clips()
        if self.pending and self.alive:
            ids, self.pending = self.pending, set()
            scene = self.doc.data["scene"]
            if land_splines.touches(scene, ids):            # сплайн или его точку сдвинули: земля под ним другая
                ids |= {i for i, e in scene.items() if "Terrain" in e["components"]}
            found = land_splines.splines(scene)
            self.send(type="change", entities={i: land_splines.with_splines(scene, i, scene.get(i), found) for i in ids})

    def request(self, channel="scene", **view):
        self.flush()
        super().request(channel, **view)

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
        elif section == "textures":
            self.send(type="textures", textures={i: v for i, v in items.items() if v})
        elif section == "controllers":
            self.send(type="controllers", controllers={i: v for i, v in items.items() if v})
        elif section == "clips":
            self.clips |= ids               # тоже перед кадром: клип в 400 КБ на каждое движение гизмо отправлять незачем
        elif section == "mixer":
            self.send(type="mixer", groups=audio_mixer.as_list(self.doc.data["mixer"]))
        elif section == "shader":
            self.send(type="shaders", shaders=graph_files.by_file(self.doc.data["shader"]))
        elif section == "vfx":
            self.send(type="vfx", vfx=graph_files.by_file(self.doc.data["vfx"]))
        elif section == "materials":
            self.send(type="materials", materials={i: v for i, v in items.items() if v})

    def stop(self):
        if not self.closing:
            self.doc.changed.disconnect(self._changed)
            self.doc.loaded.disconnect(self._reset)
        super().stop()

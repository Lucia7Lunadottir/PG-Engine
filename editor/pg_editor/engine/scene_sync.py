"""Процесс движка, который повторяет за документом: сцена, материалы, папка проекта."""
from pathlib import Path

from ..core import audio_mixer, layers, project_settings
from ..core.assets import controller_files, graph_files
from ..core.land import land_splines
from ..core.input.input_model import ordered
from .process import HOST, EngineProcess


def whole(doc, project):
    """Всё, что движку надо знать о сцене. То же самое кладётся в собранную игру."""
    data = doc.data
    found = land_splines.splines(data["scene"])
    entities = {entity_id: land_splines.with_splines(data["scene"], entity_id, entity, found) for entity_id, entity in data["scene"].items()} if found else data["scene"]
    return {"scene": Path(doc.path).stem if doc.path else "", "actions": ordered(data["input"]), "entities": entities, "materials": data["materials"], "models": data["models"], "textures": data["textures"],
            "clips": data["clips"], "controllers": controller_files.games(data["animator"]), "language": doc.language, "mixer": audio_mixer.as_list(data["mixer"]), "settings": project_settings.load(project),
            "shaders": graph_files.by_file(data["shader"]), "vfx": graph_files.by_file(data["vfx"]), "prefabs": data["prefabs"], "data": data["data"], "layers": layers.load(project)}


class SceneSync(EngineProcess):
    def __init__(self, doc, project=None, host=HOST, program="dotnet", arguments=()):
        super().__init__(host, program, arguments)
        self.doc = doc
        self.project = project
        self.pending = set()
        self._lands = LandBands()           # землю шлём движку только изменившимися полосами
        self.land_again.connect(self._land_again)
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

    def _land_again(self, message):
        """Движку некуда подставить полосы: прислать эти земли целиком."""
        for item_id in message.get("ids", []):
            self._lands.forget(item_id)
            self.pending.add(item_id)
        self.flush()

    def _reset(self):
        self.pending.clear()
        self._lands.forget()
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
            self.send(type="clips", clips={item_id: clip for item_id in ids if (clip := self.doc.data["clips"].get(item_id))})

    def flush(self):
        """Отправить накопленные правки сцены и клипов."""
        self._send_clips()
        if self.pending and self.alive:
            ids, self.pending = self.pending, set()
            scene = self.doc.data["scene"]
            if land_splines.touches(scene, ids):            # сплайн или его точку сдвинули: земля под ним другая
                ids |= {key for key, value in scene.items() if "Terrain" in value["components"]}
            found = land_splines.splines(scene)
            entities = {item_id: land_splines.with_splines(scene, item_id, scene.get(item_id), found) for item_id in ids}
            self.send(type="change", entities={entity_key: self._lands.thin(entity_key, entity) for entity_key, entity in entities.items()})

    def request(self, channel="scene", **view):
        self.flush()
        super().request(channel, **view)

    def _actions(self):
        return ordered(self.doc.data["input"])

    def _changed(self, section, ids):
        items = {item_id: self.doc.data[section].get(item_id) for item_id in ids}
        if section == "scene":
            self.pending |= ids             # отправим разом перед кадром: мышь двигается чаще, чем рисуются кадры
        elif section == "input":
            self.send(type="actions", actions=self._actions())
        elif section == "prefabs":
            self.send(type="prefabs", prefabs=items)
        elif section == "data":
            self.send(type="prefabs", data={item_key: item for item_key, item in items.items() if item})
        elif section == "models":
            self.send(type="models", models={item_key: item for item_key, item in items.items() if item})
        elif section == "textures":
            self.send(type="textures", textures={item_key: item for item_key, item in items.items() if item})
        elif section == "animator":            # контроллеры: только те файлы, где что-то поменялось
            gone = any(item is None for item in items.values())        # удалённая запись не говорит, из какого она файла: тогда все
            touched = None if gone else {item.get("file", "") for item in items.values()}
            self.send(type="controllers", controllers=controller_files.games(self.doc.data["animator"], touched))
        elif section == "clips":
            self.clips |= ids               # тоже перед кадром: клип в 400 КБ на каждое движение гизмо отправлять незачем
        elif section == "mixer":
            self.send(type="mixer", groups=audio_mixer.as_list(self.doc.data["mixer"]))
        elif section == "shader":
            self.send(type="shaders", shaders=graph_files.by_file(self.doc.data["shader"]))
        elif section == "vfx":
            self.send(type="vfx", vfx=graph_files.by_file(self.doc.data["vfx"]))
        elif section == "materials":
            self.send(type="materials", materials={item_key: item for item_key, item in items.items() if item})

    def stop(self):
        if not self.closing:
            self.doc.changed.disconnect(self._changed)
            self.doc.loaded.disconnect(self._reset)
        super().stop()


class LandBands:
    """Земля в правке для движка — только изменившиеся полосы строк (её 16.12: «завис при рисовании»; земля 1025 — 5 МБ,
    и кисть отправляла её целиком до 20 раз в секунду). Движок подставляет полосы в то, что у него есть
    (engine/src/PG.EditorHost/LandBands.cs). Что отправлено — помним; движок перезапустился (reset) — забываем."""
    FIELDS = ("Heights", "Paint", "Paint2")

    def __init__(self):
        self.sent = {}

    def forget(self, item_id=None):
        if item_id is None:
            return self.sent.clear()
        for field in self.FIELDS:
            self.sent.pop((item_id, field), None)

    def thin(self, item_id, entity):
        values = (entity or {}).get("components", {}).get("Terrain") if entity else None
        if not values:
            self.forget(item_id)                    # землю убрали: созданную заново пришлём целиком
            return entity
        thin = dict(values)
        for field in self.FIELDS:
            now = values.get(field, "")
            was = self.sent.get((item_id, field))
            self.sent[(item_id, field)] = now
            if was is None or was == now or not (now.startswith("2:") and was.startswith("2:")):
                if was == now:
                    thin[field] = {"$bands": now.count(",") + 1, "bands": {}}      # не поменялось — движок оставит своё
                continue
            old, new = was[2:].split(","), now[2:].split(",")
            if len(old) != len(new):
                continue
            thin[field] = {"$bands": len(new), "bands": {str(index): b for index, (a, b) in enumerate(zip(old, new)) if a != b}}
        return {**entity, "components": {**entity["components"], "Terrain": thin}}


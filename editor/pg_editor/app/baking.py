"""Запекание: свет (меню «Окружение → Запечь свет» и кнопка у LightProbes) и навигация (кнопка у NavMesh).
Считает движок, здесь — просьба и результат: имя файла записывается в компонент, тогда движок и игра берут готовое."""
from pathlib import Path

from PyQt6.QtCore import QObject

from ..core import presets
from ..core.document import replaced
from ..kit import tr
from ..core.log import log


class Baking(QObject):
    """Общее для запеканий. Своё у каждого: компонент, просьба движку, папка и расширение файла, строки."""
    component = preset = message = folder = suffix = words = ""

    def __init__(self, doc, workspace, engine, status):
        """status(текст) — строка внизу окна."""
        super().__init__(workspace)
        self.doc = doc
        self.workspace = workspace
        self.engine = engine
        self.status = status
        if engine:
            getattr(engine, self.message).connect(self._told)

    def bake(self, item=None):
        """item — объект с компонентом; None — первый в сцене (или новый)."""
        if not self.workspace.project or not self.doc.path:
            return self.workspace.explain("bake.no_project")
        if not self.engine:
            return
        scene = self.doc.data["scene"]
        if item not in scene or self.component not in scene[item]["components"]:
            item = next((key for key, value in scene.items() if self.component in value["components"]), None) or presets.create(self.doc, self.preset)
        self.engine.flush()             # сначала правки сцены, потом расчёт
        self.engine.send(type=self.message, id=item, file=f"{self.folder}/{Path(self.doc.path).stem}.{self.suffix}")
        self.status(self.progress(0))
        return item

    def progress(self, part):
        return str(tr(f"{self.words}.progress", round(part * 100)))

    def _told(self, message):
        if "coarse" in message:
            return log.warning(str(tr(f"{self.words}.coarse", f"{message['wanted']:g}", f"{message['coarse']:.1f}")))
        if message.get("error"):
            self.status("")
            return log.error("%s %s", tr(f"{self.words}.failed"), message["error"])
        self.status(self.progress(message.get("part", 0)))
        item = self.doc.data["scene"].get(message["id"])
        if not message.get("file") or not item or self.component not in item["components"]:
            return
        self.status("")
        log.info(str(tr(f"{self.words}.done", message["file"])))
        own = item["components"][self.component]
        # BakedAt меняется каждый раз: иначе движок не заметит, что файл новый
        values = {**own, "Baked": message["file"], "BakedAt": own.get("BakedAt", 0) + 1, **self.shown(own)}
        self.doc.edit(f"{self.words}.done", "scene", {message["id"]: replaced(item, ["components", self.component], values)})

    def shown(self, own):
        """Что поменять, чтобы запечённое стало видно. Свет: запекли в режиме Plasma — переключить на Baked (она 10.12: «запекает, но ничего не меняется»)."""
        if own.get("Mode", "Baked") == "Baked":
            return {}
        log.info(str(tr("bake.switched", own.get("Mode"))))
        return {"Mode": "Baked"}


class BakeActions(Baking):
    component = "LightProbes"
    preset = "light_probes"
    message = "bake"
    folder = "Lighting"
    suffix = "pglight"
    words = "bake"


class NavBakeActions(Baking):
    component = "NavMesh"
    preset = "nav_mesh"
    message = "bake_nav"
    folder = "Navigation"
    suffix = "pgnav"
    words = "bake_nav"

    def shown(self, own):
        return {}

    def progress(self, part):
        return str(tr("bake_nav.progress"))

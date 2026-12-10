"""Запекание: свет (меню «Окружение → Запечь свет» и кнопка у LightProbes) и навигация (кнопка у NavMesh).
Считает движок, здесь — просьба и результат: имя файла записывается в компонент, тогда движок и игра берут готовое."""
from pathlib import Path

from PyQt6.QtCore import QObject

from ..core import presets
from ..core.document import replaced
from ..kit import tr
from ..panels.console.panel import log


class Baking(QObject):
    """Общее для запеканий. Своё у каждого: компонент, просьба движку, папка и расширение файла, строки."""
    component = preset = message = folder = suffix = words = ""

    def __init__(self, doc, workspace, engine, status):
        """status(текст) — строка внизу окна."""
        super().__init__(workspace)
        self.doc, self.workspace, self.engine, self.status = doc, workspace, engine, status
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
            item = next((i for i, e in scene.items() if self.component in e["components"]), None) or presets.create(self.doc, self.preset)
        self.engine.flush()             # сначала правки сцены, потом расчёт
        self.engine.send(type=self.message, id=item, file=f"{self.folder}/{Path(self.doc.path).stem}.{self.suffix}")
        self.status(self.progress(0))
        return item

    def progress(self, part):
        return str(tr(f"{self.words}.progress", round(part * 100)))

    def _told(self, message):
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
        self.doc.edit(f"{self.words}.done", "scene", {message["id"]: replaced(item, ["components", self.component], {**own, "Baked": message["file"], "BakedAt": own.get("BakedAt", 0) + 1})})


class BakeActions(Baking):
    component, preset, message, folder, suffix, words = "LightProbes", "light_probes", "bake", "Lighting", "pglight", "bake"


class NavBakeActions(Baking):
    component, preset, message, folder, suffix, words = "NavMesh", "nav_mesh", "bake_nav", "Navigation", "pgnav", "bake_nav"

    def progress(self, part):
        return str(tr("bake_nav.progress"))

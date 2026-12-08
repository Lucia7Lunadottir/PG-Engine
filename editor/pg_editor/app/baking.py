"""Запекание света: меню «Окружение → Запечь свет». Считает движок, здесь — просьба и результат."""
from pathlib import Path

from PyQt6.QtCore import QObject

from ..core import presets
from ..core.document import replaced
from ..kit import tr
from ..panels.console.panel import log

NAME = "LightProbes"


class BakeActions(QObject):
    def __init__(self, doc, workspace, engine, status):
        """status(текст) — строка внизу окна."""
        super().__init__(workspace)
        self.doc, self.workspace, self.engine, self.status = doc, workspace, engine, status
        if engine:
            engine.bake.connect(self._told)

    def bake(self):
        if not self.workspace.project or not self.doc.path:
            return self.workspace.explain("bake.no_project")
        if not self.engine:
            return
        item = next((i for i, e in self.doc.data["scene"].items() if NAME in e["components"]), None) or presets.create(self.doc, "light_probes")
        self.engine.flush()             # сначала правки сцены, потом лучи
        self.engine.send(type="bake", id=item, file=f"Lighting/{Path(self.doc.path).stem}.pglight")
        self.status(str(tr("bake.progress", 0)))

    def _told(self, message):
        if message.get("error"):
            self.status("")
            return log.error("%s %s", tr("bake.failed"), message["error"])
        self.status(str(tr("bake.progress", round(message["part"] * 100))))
        item = self.doc.data["scene"].get(message["id"])
        if not message.get("file") or not item or NAME not in item["components"]:
            return
        self.status("")
        log.info(str(tr("bake.done", message["file"])))
        own = item["components"][NAME]
        # BakedAt меняется каждый раз: иначе движок не заметит, что файл новый
        self.doc.edit("bake.done", "scene", {message["id"]: replaced(item, ["components", NAME], {**own, "Baked": message["file"], "BakedAt": own.get("BakedAt", 0) + 1})})

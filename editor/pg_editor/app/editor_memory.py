"""Что редактор помнит о проекте между запусками: последнюю открытую сцену и где стояла камера сцены в каждой сцене.

Лежит в Library/EditorState.json — это кэш редактора, а не часть игры: в сборку не идёт, удалить можно без потерь.
"""
import json
from pathlib import Path

from PyQt6.QtGui import QVector3D

from ..core import layout
from ..core.log import log

FILE_NAME = "EditorState.json"


class EditorMemory:
    """Память одного проекта. project — папка Assets; camera — камера окна «Сцена» (OrbitCamera)."""

    def __init__(self, project, camera):
        self.project = Path(project)
        self.camera = camera
        self.file = layout.library(project) / FILE_NAME
        self.state = self._read()

    def _read(self):
        try:
            state = json.loads(self.file.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            return {"scene": "", "cameras": {}}
        if not isinstance(state, dict):
            return {"scene": "", "cameras": {}}
        state.setdefault("scene", "")
        state.setdefault("cameras", {})
        return state

    def _write(self):
        try:
            self.file.parent.mkdir(parents=True, exist_ok=True)
            self.file.write_text(json.dumps(self.state, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
        except OSError as error:
            log.warning("%s", error)

    def _key(self, scene_path):
        """Сцена — путём от Assets, чтобы проект можно было перенести в другую папку."""
        try:
            return Path(scene_path).resolve().relative_to(self.project.resolve()).as_posix()
        except ValueError:
            return ""

    def last_scene(self):
        """Сцена, открытая в прошлый раз; None — не было или файла уже нет."""
        scene = self.project / self.state["scene"] if self.state["scene"] else None
        return scene if scene is not None and scene.is_file() else None

    def remember(self, scene_path):
        """Запомнить камеру этой сцены и то, что она открыта. Без пути (новая несохранённая сцена) — ничего."""
        key = self._key(scene_path) if scene_path else ""
        if not key:
            return
        camera = self.camera
        target = camera.target
        self.state["scene"] = key
        self.state["cameras"][key] = {
            "target": [target.x(), target.y(), target.z()],
            "yaw": camera.yaw,
            "pitch": camera.pitch,
            "distance": camera.distance,
            "orthographic": camera.orthographic,
        }
        self._write()

    def restore(self, scene_path):
        """Поставить камеру туда, где она была в этой сцене. False — в этой сцене камеру ещё не запоминали."""
        saved = self.state["cameras"].get(self._key(scene_path)) if scene_path else None
        if not saved:
            return False
        try:
            x, y, z = (float(value) for value in saved["target"])
            self.camera.target = QVector3D(x, y, z)
            self.camera.yaw = float(saved["yaw"])
            self.camera.pitch = float(saved["pitch"])
            self.camera.distance = float(saved["distance"])
            self.camera.orthographic = bool(saved.get("orthographic", False))
        except (KeyError, TypeError, ValueError):
            return False
        return True

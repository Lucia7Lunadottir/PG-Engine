"""Режим префаба, как Prefab Mode в Unity: двойной щелчок по .pgprefab открывает его одного — «Иерархия», «Сцена» и
«Свойства» правят сам префаб. Ctrl+S пишет файл префаба; «‹» в шапке «Иерархии» (C#: Hierarchy/PrefabHeader.cs) возвращает сцену, и её копии префаба берут
новый образец (так же, как при открытии сцены, — prefab_files.refresh).

Перед входом сцена сохраняется по обычному вопросу «Сохранить изменения?» (как при открытии другой сцены): история
отмены у префаба своя, а сцена потом открывается заново из файла."""
from copy import deepcopy
from pathlib import Path

from PyQt6.QtCore import QObject, pyqtSignal

from ..core import document, presets


class PrefabStage(QObject):
    changed = pyqtSignal()             # вошли в префаб или вышли

    def __init__(self, workspace):
        super().__init__()
        self.workspace = workspace
        self.key = None                # открытый префаб: Prefabs/Tree.pgprefab; None — открыта сцена
        self.root = None
        self.scene_path = None         # куда вернуться

    @property
    def doc(self):
        return self.workspace.doc

    @property
    def name(self):
        return Path(self.key).stem if self.key else ""

    def open(self, path):
        """Открыть префаб. False — остались, где были (не сохранили сцену, файл испорчен)."""
        ws = self.workspace
        if not ws.project:
            return False
        if self.key is not None and not self.close():
            return False
        if not ws.can_discard():
            return False
        try:
            key = ws.prefabs.key(path)
            content = ws.prefabs.read(key)
            data = document.validate({"format": document.FORMAT, "scene": deepcopy(content["items"])})
        except (OSError, ValueError) as error:
            ws.error("prefab.bad", error)
            return False
        self.scene_path, self.key, self.root = self.doc.path, key, content["root"]
        self.doc.reset(data)
        self.doc.select("scene", [self.root])
        self.changed.emit()
        self.tell_engine()
        return True

    def save(self):
        """Ctrl+S в префабе: записать его файл."""
        self.workspace.finish_typing()
        scene = self.doc.data["scene"]
        items = {item_key: {key: deepcopy(value) for key, value in record.items() if key != "source"} for item_key, record in scene.items()}
        root = self.root if self.root in items else next((item_key for item_key, item in items.items() if item.get("parent") is None), None)
        if root is None:
            return False
        try:
            self.workspace.prefabs.write(self.key, {"root": root, "items": items})
        except OSError as error:
            self.workspace.error("file.save_failed", error)
            return False
        self.doc.undo.setClean()
        return True

    def forget(self):
        """Открыли другую сцену поверх префаба: режим префаба кончился (о несохранённом уже спросили)."""
        if self.key is not None:
            self.key = self.root = None
            self.changed.emit()
            self.tell_engine()

    def tell_engine(self):
        """Своё солнце и небо в префабе (в нём их нет — было черно; движок: Scene/StageLight.cs). И после перезапуска движка."""
        engine = getattr(self.workspace.window, "engine", None)
        if engine is not None and engine.alive:
            engine.send(type="stage_light", on=self.key is not None)

    def close(self):
        """«‹» в «Иерархии»: спросить про несохранённое в префабе и открыть сцену, из которой пришли."""
        if self.key is None:
            return True
        if not self.workspace.can_discard():
            return False
        back = self.scene_path
        self.doc.undo.setClean()                         # уже спросили; load не должен спрашивать снова
        if not (back and self.workspace.load(back)):     # load сам выходит из режима (forget)
            self.forget()
            self.doc.reset(presets.starter(self.doc))
        return True

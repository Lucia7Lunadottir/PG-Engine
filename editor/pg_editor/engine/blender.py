"""Превратить .fbx, .obj или .blend в .glb, а .pony — с помощью Pony Creator (engine/pony_creator.py).

.fbx, .obj и .blend переводит движок (`PG.EditorHost.dll --model`, engine/src/PG.Import/Models.cs): FBX без костей и анимаций —
своим кодом, без Blender (её решение 16.12); остальное пока — установленный Blender, его движок зовёт сам. .blend — всегда Blender."""
from pathlib import Path

from PyQt6.QtCore import QObject, QProcess, QProcessEnvironment, pyqtSignal

from . import pony_creator
from .process import HOST




class ModelConverter(QObject):
    done = pyqtSignal(str)          # готовый файл
    failed = pyqtSignal(str)

    def __init__(self):
        super().__init__()
        self.process = None

    @property
    def busy(self):
        return self.process is not None

    def convert(self, source):
        source = Path(source)
        if self.process:
            return self.failed.emit("model.busy")
        target = source.with_suffix(".glb")
        # свой пишем рядом под другим именем: сбой не испортит прежнюю модель
        draft = source.with_name(f".{source.stem}.new.glb")
        run = self._command(source, draft)
        if isinstance(run, str):
            return self.failed.emit(run)
        self.process = QProcess(self)
        environment = QProcessEnvironment.systemEnvironment()
        environment.insert("QT_QPA_PLATFORM", "offscreen")      # Pony Creator — без окна
        self.process.setProcessEnvironment(environment)
        self.process.finished.connect(lambda code, _s: self._finished(code, draft, target))
        self.process.start(*run)

    @staticmethod
    def _command(source, draft):
        """(программа, аргументы) или ключ перевода ошибки: кого звать — по окончанию файла."""
        if source.suffix.lower() == pony_creator.SUFFIX:
            return pony_creator.command(source, draft) or "model.no_pony_creator"
        return "dotnet", [str(HOST), "--model", str(source), str(draft)]

    def _finished(self, code, draft, target):
        self.process.deleteLater()
        self.process = None
        if code == 2:
            draft.unlink(missing_ok=True)
            return self.failed.emit("model.no_blender")         # своим кодом не вышло (кости, анимации, OBJ), а Blender нет
        if code == 0 and draft.exists():
            draft.replace(target)
            self.done.emit(str(target))
        else:
            draft.unlink(missing_ok=True)
            self.failed.emit("model.pony_failed" if target.with_suffix(pony_creator.SUFFIX).exists() else "model.failed")

    def stop(self):
        if self.process:
            self.process.blockSignals(True)
            self.process.kill()
            self.process.waitForFinished(1000)

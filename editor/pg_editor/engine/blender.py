"""Превратить .blend, .fbx или .obj в .glb с помощью установленного Blender."""
from pathlib import Path
import shutil

from PyQt6.QtCore import QObject, QProcess, pyqtSignal

SCRIPT = """
import bpy, sys
source, target = sys.argv[sys.argv.index("--") + 1:]
if not source.lower().endswith(".blend"):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if source.lower().endswith(".fbx"):
        if "fbx_import" in dir(bpy.ops.wm):
            bpy.ops.wm.fbx_import(filepath=source)
        else:
            bpy.ops.import_scene.fbx(filepath=source)
    else:
        bpy.ops.wm.obj_import(filepath=source)
bpy.ops.export_scene.gltf(filepath=target, export_format="GLB", export_apply=True)
"""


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
        program, source = shutil.which("blender"), Path(source)
        if self.process:
            return self.failed.emit("model.busy")
        if not program:
            return self.failed.emit("model.no_blender")
        target = source.with_suffix(".glb")
        # свой пишем рядом под другим именем: сбой не испортит прежнюю модель
        draft = source.with_name(f".{source.stem}.new.glb")
        self.process = QProcess(self)
        self.process.finished.connect(lambda code, _s: self._finished(code, draft, target))
        # --disable-autoexec: чужой .blend не запустит свои скрипты
        opened = [str(source)] if source.suffix.lower() == ".blend" else []
        self.process.start(program, ["--background", "--disable-autoexec", *opened, "--python-exit-code", "1",
                                     "--python-expr", SCRIPT, "--", str(source), str(draft)])

    def _finished(self, code, draft, target):
        self.process.deleteLater()
        self.process = None
        if code == 0 and draft.exists():
            draft.replace(target)
            self.done.emit(str(target))
        else:
            draft.unlink(missing_ok=True)
            self.failed.emit("model.failed")

    def stop(self):
        if self.process:
            self.process.blockSignals(True)
            self.process.kill()
            self.process.waitForFinished(1000)

"""Сборка игры по шагам: упаковать движок, сложить файлы, проверить."""
import hashlib
import os
from pathlib import Path
import shutil
import sys
import threading

from PyQt6.QtCore import QObject, QProcess, QProcessEnvironment, QStandardPaths, pyqtSignal

from ..core import build_settings, layout
from ..kit import ROOT
from . import game_files, graphics_bundle, scripts
from .process import HOST

ENGINE = ROOT.parents[1] / "engine"
SKIP = {"bin", "obj", "build", "build-win", "tests"}
STEPS = {"engine": (0.0, .35), "files": (.35, .65), "check": (.65, .97), "place": (.97, 1.0)}


def fingerprint(engine):
    """Отпечаток исходников движка: тот же — упаковывать заново незачем."""
    lines = []
    for place, folders, files in os.walk(engine):
        folders[:] = sorted(folder for folder in folders if folder not in SKIP and not folder.startswith("."))
        for name in sorted(files):
            info = (Path(place) / name).stat()
            lines.append(f"{place}/{name} {info.st_mtime_ns} {info.st_size}")
    return hashlib.sha256("\n".join(lines).encode()).hexdigest()


class GameBuilder(QObject):
    step = pyqtSignal(str, float)           # что делается, сколько готово всего
    shaders = pyqtSignal(dict)              # при проверке: шейдеры и варианты — прошло, всего; exact — «всего» точно (по прошлой сборке)
    finished = pyqtSignal(str, str)         # папка игры, ошибка; одно из двух пусто
    _copied = pyqtSignal(str, str)          # программа, ошибка: из другого потока
    _part = pyqtSignal(float)

    def __init__(self, engine=ENGINE, cache=None):
        super().__init__()
        self.engine = Path(engine)
        self.cache = Path(cache or QStandardPaths.writableLocation(QStandardPaths.StandardLocation.GenericCacheLocation)) / "pg-engine/player"
        self.process = None
        self.busy = False
        self.said = []
        self._copied.connect(self._files_done)
        self._part.connect(lambda part: self._tell("files", part))

    def build(self, project, values, start):
        """start — первое сообщение игре. Скрипты к этому времени уже собраны."""
        if self.busy:
            return
        self.busy = True
        self.project = Path(project)
        self.values = dict(values)
        self.start = start
        self.said = []
        self.place = build_settings.place(values)
        self.draft = self.place.with_name(f".{self.place.name}.building")        # точка впереди: такую папку заводим только мы
        if not build_settings.is_ours(self.place):
            return self._end(error="build.foreign")
        self.apis = build_settings.graphics_order(self.values)
        self.waiting = list(self.apis)          # под какие API движок ещё упаковать
        self.player = self.cache / self.flavour if len(self.apis) == 1 else self.cache / f"{self.values['target']}-{'-'.join(api.lower() for api in self.apis)}.bundle"
        self._tell("engine", 0)
        self._pack_engine()

    def flavour_of(self, api):
        """Своя копия движка на каждую пару «система + графический API»: linux-x64, win-x64-direct3d11."""
        return self.values["target"] if api == "Vulkan" else f"{self.values['target']}-{api.lower()}"

    @property
    def flavour(self):
        return self.flavour_of(build_settings.graphics_order(self.values)[0])

    def stop(self):
        if self.process:
            process, self.process = self.process, None
            process.blockSignals(True)
            process.kill()
            process.waitForFinished(1000)
        if self.busy:
            self._end(error="build.stopped")

    def _tell(self, name, part):
        low, high = STEPS[name]
        self.step.emit(name, low + (high - low) * part)

    def _end(self, folder="", error=""):
        self.busy = False
        if error and error != "build.foreign":
            shutil.rmtree(self.draft, ignore_errors=True)
        self.finished.emit(str(folder), error)

    # --- движок -----------------------------------------------------------------------
    def _pack_engine(self):
        """Упаковать движок под следующий API из списка; все готовы — сложить их в одну копию (graphics_bundle)."""
        if not self.waiting:
            return self._bundle()
        self.api = self.waiting.pop(0)
        self._tell("engine", (len(self.apis) - len(self.waiting) - 1) / len(self.apis))
        self.print = fingerprint(self.engine)
        folder = self.cache / self.flavour_of(self.api)
        mark = self.cache / f"{self.flavour_of(self.api)}.print"
        if mark.exists() and mark.read_text() == self.print and folder.is_dir():
            return self._pack_engine()
        publish = ["publish", str(self.engine / "src/PG.EditorHost"), "-c", "Release", "-r", self.values["target"], "--self-contained", "true",
                   "--artifacts-path", str(self.cache / f"work-{self.api.lower()}"), "-o", str(folder), "-p:DebugType=none",
                   f"-p:StrideGraphicsApi={self.api}", "-v", "quiet", "--nologo"]
        shutil.rmtree(folder, ignore_errors=True)
        # без sh: так сборка идёт и на Windows. Родные библиотеки под Windows с Linux собирает mingw (build-native-windows.sh);
        # на самой Windows они приезжают готовыми вместе с движком
        if self.values["target"] == build_settings.WINDOWS and self.api == self.apis[0] and sys.platform != "win32":
            return self._run("sh", [str(self.engine / "build-native-windows.sh")],
                             lambda code: self._engine_done(code) if code else self._run("dotnet", publish, self._engine_done))
        self._run("dotnet", publish, self._engine_done)

    def _engine_done(self, code):
        if code != 0:
            return self._end(error="\n".join(line for line in self.said if "error" in line)[-1500:] or "build.engine_failed")
        (self.cache / f"{self.flavour_of(self.api)}.print").write_text(self.print)
        self._pack_engine()

    def _bundle(self):
        if len(self.apis) > 1:
            try:
                graphics_bundle.compose({api: self.cache / self.flavour_of(api) for api in self.apis}, self.player, HOST.name)
            except (OSError, ValueError) as error:
                return self._end(error=str(error))
        self._copy()

    # --- файлы --------------------------------------------------------------------------
    def _copy(self):
        self._tell("files", 0)
        shutil.rmtree(self.draft, ignore_errors=True)
        code = scripts.game_dll(self.project) if scripts.has_scripts(self.project) else None
        threading.Thread(target=self._copy_aside, args=(code,), daemon=True).start()

    def _copy_aside(self, code):
        last = [0.0]

        def tell(part):
            if part - last[0] > .01:
                last[0] = part
                self._part.emit(part)
        try:
            exe = game_files.Packer(self.player, HOST, self.project, self.values, self.start, code, self.draft, tell).run()
            game_files.licenses(self.engine / "licenses.json", self.draft)
            self._copied.emit(str(exe), "")
        except (OSError, ValueError) as error:
            self._copied.emit("", str(error))

    def _files_done(self, exe, error):
        if not self.busy:
            return
        if error:
            return self._end(error=error)
        self.exe = Path(exe)
        if self.values["target"] != build_settings.LINUX:
            return self._finish()               # чужую программу здесь не запустить
        self._tell("check", .1)
        if not self.values.get("strip", True):
            self._all_shaders()
        known, exact = self._shader_reference()
        self._run(str(self.exe), ["--player", str(self.draft / "Data"), "--check"], self._checked, {"PG_SHADER_EXPECTED": known, "PG_SHADER_EXACT": "1" if exact else ""})

    def _all_shaders(self):
        """«Вырезать неиспользуемые шейдеры» выключено: в игру едут все, что знает редактор, а не только пройденные проверкой."""
        for folder in (layout.library(self.project) / "Shaders").glob("linux-*-vulkan"):
            shutil.copytree(folder, self.draft / "Data" / "Shaders" / folder.name, dirs_exist_ok=True)

    def _shader_reference(self):
        """Сколько шейдеров ждать: прошлая сборка этой игры знает точно, кэш редактора — примерно (в нём и шейдеры самого редактора)."""
        for folder, exact in ((self.place / "Data/Shaders", True), (layout.library(self.project) / "Shaders", False)):
            found = sorted(path.parent for path in folder.glob("*/effects"))
            if found:
                return str(found[0]), exact
        return "", False

    # --- проверка -----------------------------------------------------------------------------
    def _checked(self, code):
        """Игру прошли по всем сценам без окна. Упала — такую сборку не отдаём."""
        if code != 0:
            return self._end(error="\n".join(self.said[-12:]) or "build.check_failed")
        self._finish()

    def _finish(self):
        self._tell("place", 0)
        try:
            game_files.replace(self.draft, self.place)
        except OSError as error:
            return self._end(error=str(error))
        self._tell("place", 1)
        self._end(folder=self.place)

    @property
    def problems(self):
        """Что игра сказала во время проверки."""
        return [line.removeprefix("error: ") for line in self.said if line.startswith("error: ")]

    # --- процесс ---------------------------------------------------------------------------------
    def _run(self, program, arguments, done, more=None):
        self.process, self.said = QProcess(self), []
        environment = QProcessEnvironment.systemEnvironment()
        for name, value in {"DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_NOLOGO": "1", "PG_SILENT": "1", **(more or {})}.items():
            environment.insert(name, value)
        self.process.setProcessEnvironment(environment)
        self.process.setProcessChannelMode(QProcess.ProcessChannelMode.MergedChannels)
        self.process.readyReadStandardOutput.connect(self._read)
        self.process.finished.connect(lambda code, status: self._ended(code if status == QProcess.ExitStatus.NormalExit else 1, done))
        self.process.errorOccurred.connect(lambda error: error == QProcess.ProcessError.FailedToStart and self._end(error=program))
        self.process.start(program, arguments)

    def _read(self):
        lines = bytes(self.process.readAllStandardOutput()).decode(errors="replace").splitlines()
        self.said += [line for line in lines if not line.startswith("shaders: ")]
        if counts := [line.split()[1:] for line in lines if line.startswith("shaders: ") and len(line.split()) == 6]:
            passed, total, done, variants, exact = map(int, counts[-1])
            self.shaders.emit({"passed": passed, "total": total, "done": done, "variants": variants, "exact": bool(exact)})
            self._tell("check", .1 + .9 * min(done / max(variants, 1), 1))

    def _ended(self, code, done):
        if process := self.process:
            self._read()
            self.process = None
            process.deleteLater()
            done(code)

"""Сборка C#-скриптов проекта: <проект>/Scripts/*.cs -> <проект>/.pg/bin/Game.dll."""
import hashlib
import json
from pathlib import Path
import re
from xml.sax.saxutils import escape

from PyQt6.QtCore import QObject, QProcess, QProcessEnvironment, pyqtSignal

from ..core import schema
from .process import HOST

PROBLEM = re.compile(r"^(?P<file>.+?)\((?P<line>\d+),\d+\): (?P<kind>error|warning) (?P<code>\w+): (?P<text>.+?)(?: \[.*)?$")

PROJECT = """<Project>
  <!-- Создано PG Engine. Этот файл можно открыть в UniPy Studio. -->
  <PropertyGroup>
    <BaseIntermediateOutputPath>.pg/obj/</BaseIntermediateOutputPath>
  </PropertyGroup>
  <Import Project="Sdk.props" Sdk="Microsoft.NET.Sdk" />
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <AssemblyName>Game</AssemblyName>
    <RootNamespace>Game</RootNamespace>
    <OutputPath>.pg/bin/</OutputPath>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
    <EnableDefaultItems>false</EnableDefaultItems>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="Scripts/**/*.cs" />
  </ItemGroup>
  <Import Project=".pg/Engine.props" />
  <Import Project="Sdk.targets" Sdk="Microsoft.NET.Sdk" />
</Project>
"""

ENGINE = """<Project>
  <!-- Где лежит движок на этом компьютере. Переписывается при каждой сборке. -->
  <ItemGroup>
    <Using Include="PG" />
    <Using Include="System.Numerics" />
    <Reference Include="{folder}/PG.Game.dll" Private="false" />
    <Reference Include="{folder}/PG.Core.dll" Private="false" />
    <Reference Include="{folder}/Friflo.Engine.ECS.dll" Private="false" />
    <Compile Include="$(MSBuildThisFileDirectory)GameInput.g.cs" Condition="Exists('$(MSBuildThisFileDirectory)GameInput.g.cs')" />
    <Analyzer Include="{folder}/PG.Generators.dll" />
  </ItemGroup>
</Project>
"""

SOLUTION = """<Solution>
  <Project Path="Game.csproj" />
</Solution>
"""

SCRIPT = """// Компонент: данные, которые можно повесить на объект.
// Собери скрипты (Ctrl+B), и «{name}» появится в «Добавить компонент».
public struct {name} : IComponent
{{
    public float Speed;

    // значения для нового объекта
    public {name}() => Speed = 2f;
}}

// Система: что делать каждый кадр со всеми объектами, у которых есть {name}.
public static class {name}System
{{
    // ref — меняю, in — только читаю
    [System]
    public static void Run(ref Transform transform, in {name} {variable}, in Time time)
    {{
        // Твой код. Например, сдвинуть объект вправо:
        //     transform.Position.X += {variable}.Speed * time.Delta;
        //
        // Нужно управление? Добавь в скобки наверху «in GameInput input» и пиши input.Move.X,
        // input.Jump.Pressed — всё, что есть на вкладке «Управление».
    }}
}}
"""


def script_text(name):
    return SCRIPT.format(name=name, variable=name[0].lower() + name[1:])


def write_project(project, host=HOST):
    """Файлы, по которым C# и UniPy Studio понимают код игры. Существующий Game.csproj не трогаем."""
    project = Path(project)
    (project / ".pg").mkdir(exist_ok=True)
    for name, text in (("Game.csproj", PROJECT), ("Game.slnx", SOLUTION)):
        if not (project / name).exists():
            (project / name).write_text(text, encoding="utf-8")
    engine = project / ".pg/Engine.props"
    text = ENGINE.format(folder=escape(str(Path(host).parent), {'"': "&quot;"}))
    if not engine.exists() or engine.read_text(encoding="utf-8") != text:
        engine.write_text(text, encoding="utf-8")


def has_scripts(project):
    return any((Path(project) / "Scripts").rglob("*.cs"))


def fingerprint(project, host=HOST):
    """Отпечаток кода: тот же — собирать нечего. Файлы не читаются, хватает имени, времени и размера."""
    project = Path(project)
    files = [*sorted((project / "Scripts").rglob("*.cs")), project / "Game.csproj", project / ".pg/GameInput.g.cs",
             Path(host).parent / "PG.Game.dll", Path(host).parent / "PG.Generators.dll"]
    lines = []
    for path in files:
        if path.exists():
            info = path.stat()
            lines.append(f"{path} {info.st_mtime_ns} {info.st_size}")
    return hashlib.sha256("\n".join(lines).encode()).hexdigest()


def game_dll(project):
    return Path(project) / ".pg/bin/Game.dll"


def load_components(project):
    """Компоненты, известные с прошлой сборки: код проекта при этом не запускается."""
    try:
        raw = json.loads((Path(project) / ".pg/components.json").read_text(encoding="utf-8"))
        schema.set_project_components(raw)
    except (OSError, ValueError):
        schema.set_project_components({})


class ScriptBuilder(QObject):
    built = pyqtSignal()
    failed = pyqtSignal()
    problem = pyqtSignal(bool, str)     # это ошибка?, текст

    def __init__(self, host=HOST):
        super().__init__()
        self.host, self.process, self.project, self.print = Path(host), None, None, ""

    @property
    def busy(self):
        return self.process is not None

    def build(self, project):
        if self.busy:
            return
        self.project = Path(project)
        try:
            write_project(self.project, self.host)
            self.print = fingerprint(self.project, self.host)
            if self._is_fresh():
                return self.built.emit()
        except OSError as error:
            return self._fail(str(error))
        # пакеты у игры не меняются: искать их заново при каждой сборке незачем
        known = ["--no-restore"] if (self.project / ".pg/obj/project.assets.json").exists() else []
        self._run(["build", "Game.csproj", "-c", "Release", "-v", "quiet", "--nologo", "-clp:NoSummary", "-p:RunAnalyzers=false", *known], self._compiled)

    def _is_fresh(self):
        """С прошлой удачной сборки ничего не изменилось."""
        mark = self.project / ".pg/built"
        return game_dll(self.project).exists() and mark.exists() and mark.read_text() == self.print

    def stop(self):
        if self.process:
            process, self.process = self.process, None
            process.blockSignals(True)
            process.kill()
            process.waitForFinished(1000)

    def _run(self, arguments, done):
        self.process = QProcess(self)
        environment = QProcessEnvironment.systemEnvironment()
        environment.insert("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
        environment.insert("DOTNET_NOLOGO", "1")
        self.process.setProcessEnvironment(environment)
        self.process.setWorkingDirectory(str(self.project))
        self.process.finished.connect(lambda code, _status: self._done(code, done))
        self.process.errorOccurred.connect(
            lambda error: error == QProcess.ProcessError.FailedToStart and self._fail("dotnet?"))
        self.process.start("dotnet", arguments)

    def _done(self, code, done):
        process, self.process = self.process, None
        if process:
            out = bytes(process.readAllStandardOutput()).decode(errors="replace")
            err = bytes(process.readAllStandardError()).decode(errors="replace")
            process.deleteLater()
            done(code, out, err)

    def _fail(self, text):
        self.process = None
        if text:
            self.problem.emit(True, text)
        self.failed.emit()

    def _compiled(self, code, out, err):
        found = list(dict.fromkeys(m.groups() for m in map(PROBLEM.match, (out + err).splitlines()) if m))
        for file, line, kind, number, text in found:
            path = Path(file)
            name = path.relative_to(self.project) if path.is_relative_to(self.project) else path.name
            self.problem.emit(kind == "error", f"{name}:{line}  {text}  ({number})")
        if code != 0:
            known = any(kind == "error" for _f, _l, kind, _n, _t in found)
            return self._fail("" if known else (out + err).strip()[-1500:])
        self._run([str(self.host), "--describe", str(game_dll(self.project))], self._described)

    def _described(self, code, out, err):
        try:
            raw = json.loads(out)
            schema.set_project_components(raw)
            (self.project / ".pg/components.json").write_text(json.dumps(raw, indent=1), encoding="utf-8")
            (self.project / ".pg/built").write_text(self.print)
        except (ValueError, OSError) as error:
            return self._fail(err.strip()[-1500:] or str(error))
        self.built.emit()

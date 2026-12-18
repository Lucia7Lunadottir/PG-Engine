"""Сборка C#-скриптов проекта: Scripts/*.cs -> Library/bin/Game.dll (у старых проектов вместо Library — .pg)."""
import hashlib
import json
from pathlib import Path
import re
from xml.sax.saxutils import escape

from PyQt6.QtCore import QObject, QProcess, QProcessEnvironment, pyqtSignal

from ..core import build_settings, layers, layout, schema
from ..core.logic import files as logic_files
from ..core.logic import project_nodes
from ..kit import tr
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
  <PropertyGroup>
    <!-- Scripting Defines выбранного профиля сборки -->
    <DefineConstants>$(DefineConstants);{defines}</DefineConstants>
  </PropertyGroup>
  <ItemGroup>
    <Using Include="PG" />
    <!-- Random — наш; тот, что в .NET, — System.Random -->
    <Using Include="PG.Random" Alias="Random" />
    <Using Include="System.Numerics" />
    <!-- IEnumerator: корутины -->
    <Using Include="System.Collections" />
    <Reference Include="{folder}/PG.Game.dll" Private="false" />
    <Reference Include="{folder}/PG.Core.dll" Private="false" />
    <Reference Include="{folder}/PG.Ui.dll" Private="false" />
    <Reference Include="{folder}/Friflo.Engine.ECS.dll" Private="false" />
    <Compile Include="$(MSBuildThisFileDirectory)*.g.cs" />{removed}
    <Analyzer Include="{folder}/PG.Generators.dll" />
  </ItemGroup>
</Project>
"""

SOLUTION = """<Solution>
  <Project Path="Game.csproj" />
</Solution>
"""

SCRIPT = """public partial struct {name} : IComponent
{{
    [Header("Движение")]
    [Range(0, 20)]
    public float Speed = 2f;

    // Каждый кадр, для каждого объекта с компонентом {name}.
    // ref — меняю, in — только читаю. Нужно управление? Допиши в скобки: in GameInput input
    void Update(ref Transform transform, in Time time)
    {{
        // transform.Position.X += Speed * time.Delta;
    }}
}}
"""


def script_text(name):
    return SCRIPT.format(name=name)


def editor_defines(project):
    """Какие Scripting Defines действуют в редакторе: выбранного профиля и PG_EDITOR."""
    profiles, active = build_settings.load_profiles(project)
    return [*build_settings.defines(profiles[active]["defines"]), build_settings.EDITOR]


def write_project(project, host=HOST, defines=None):
    """Файлы, по которым C# и UniPy Studio понимают код игры. Существующий Game.csproj не трогаем. defines — None: как в редакторе."""
    home = layout.root(project)
    library = layout.library(project)
    library.mkdir(exist_ok=True)
    layers.write_code(project)
    for name, text in (("Game.csproj", layout.rewritten(PROJECT) if layout.is_new(project) else PROJECT), ("Game.slnx", SOLUTION)):
        if not (home / name).exists():
            (home / name).write_text(text, encoding="utf-8")
    engine = library / "Engine.props"
    # C# «Логики», чей граф удалили, не собирается: исправить его уже нечем, а сломанный он валил всю сборку (её 12.12)
    removed = "".join(f'\n    <Compile Remove="{escape(str(path), {chr(34): "&quot;"})}" />' for path, _key in logic_files.orphans(project))
    text = ENGINE.format(folder=escape(str(Path(host).parent), {'"': "&quot;"}), defines=";".join(editor_defines(project) if defines is None else defines),
                         removed=removed)
    if not engine.exists() or engine.read_text(encoding="utf-8") != text:
        engine.write_text(text, encoding="utf-8")


def has_scripts(project):
    return any((Path(project) / "Scripts").rglob("*.cs"))


def draws_gizmos(project):
    """Есть ли в скриптах OnDrawGizmos или OnDrawGizmosSelected: тогда «Сцене» нужен код игры."""
    for file in (Path(project) / "Scripts").rglob("*.cs"):
        try:
            if "OnDrawGizmos" in file.read_text(encoding="utf-8", errors="replace"):
                return True
        except OSError:
            continue
    return False


def fingerprint(project, host=HOST):
    """Отпечаток кода: тот же — собирать нечего. Файлы не читаются, хватает имени, времени и размера."""
    project = Path(project)
    files = [*sorted((project / "Scripts").rglob("*.cs")), layout.root(project) / "Game.csproj", *sorted(layout.library(project).glob("*.g.cs")),
             Path(host).parent / "PG.Game.dll", Path(host).parent / "PG.Generators.dll"]
    lines = []
    for path in files:
        if path.exists():
            info = path.stat()
            lines.append(f"{path} {info.st_mtime_ns} {info.st_size}")
    props = layout.library(project) / "Engine.props"
    lines.append(props.read_text(encoding="utf-8") if props.exists() else "")       # сменили Defines — код другой
    return hashlib.sha256("\n".join(lines).encode()).hexdigest()


def game_dll(project):
    return layout.library(project) / "bin/Game.dll"


def load_components(project):
    """Компоненты, известные с прошлой сборки: код проекта при этом не запускается."""
    try:
        raw = json.loads((layout.library(project) / "components.json").read_text(encoding="utf-8"))
        schema.set_project_components(raw)
    except (OSError, ValueError):
        schema.set_project_components({})


class ScriptBuilder(QObject):
    built = pyqtSignal()
    failed = pyqtSignal()
    problem = pyqtSignal(bool, str)     # это ошибка?, текст

    def __init__(self, host=HOST):
        super().__init__()
        self.host = Path(host)
        self.process = None
        self.project = None
        self.print = ""

    @property
    def busy(self):
        return self.process is not None

    def build(self, project, defines=None):
        """defines — Scripting Defines для готовой игры; None — сборка для редактора."""
        if self.busy:
            return
        self.project = Path(project)
        try:
            write_project(self.project, self.host, defines)
            for path, key in logic_files.orphans(self.project):
                self.problem.emit(False, str(tr("logic.orphan")).format(path.relative_to(self.project).as_posix(), key))
            self.print = fingerprint(self.project, self.host)
            if self._is_fresh():
                schema.SCRIPTS["broken"] = False
                return self.built.emit()
        except OSError as error:
            return self._fail(str(error))
        # пакеты у игры не меняются: искать их заново при каждой сборке незачем
        known = ["--no-restore"] if (layout.library(self.project) / "obj/project.assets.json").exists() else []
        self._run(["build", "Game.csproj", "-c", "Release", "-v", "quiet", "--nologo", "-clp:NoSummary", "-p:RunAnalyzers=false", *known], self._compiled)

    def _is_fresh(self):
        """С прошлой удачной сборки ничего не изменилось."""
        mark = layout.library(self.project) / "built"
        return game_dll(self.project).exists() and mark.exists() and mark.read_text() == self.print

    def _folder(self):
        return layout.root(self.project)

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
        self.process.setWorkingDirectory(str(self._folder()))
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
        schema.SCRIPTS["broken"] = True             # «Свойства» предупредят, что поля скриптов могут быть старыми
        if text:
            self.problem.emit(True, text)
        self.failed.emit()

    def _compiled(self, code, out, err):
        found = list(dict.fromkeys(match.groups() for match in map(PROBLEM.match, (out + err).splitlines()) if match))
        for file, line, kind, number, text in found:
            path = Path(file)
            home = layout.root(self.project)
            name = path.relative_to(home) if path.is_relative_to(home) else path.name
            self.problem.emit(kind == "error", f"{name}:{line}  {text}  ({number})")
        if code != 0:
            known = any(kind == "error" for _f, _l, kind, _n, _t in found)
            return self._fail("" if known else (out + err).strip()[-1500:])
        self._after()

    def _after(self):
        """Собралось: узнать, какие в игре компоненты."""
        self._run([str(self.host), "--describe", str(game_dll(self.project))], self._described)

    def _described(self, code, out, err):
        try:
            raw = json.loads(out)
            schema.set_project_components(raw)
            for problem in project_nodes.problems(raw):
                self.problem.emit(False, f"[LogicNode] {problem}")          # предупреждение, не ошибка: остальное собралось
            (layout.library(self.project) / "components.json").write_text(json.dumps(raw, indent=1), encoding="utf-8")
            (layout.library(self.project) / "built").write_text(self.print)
            schema.SCRIPTS["broken"] = False
        except (ValueError, OSError) as error:
            return self._fail(err.strip()[-1500:] or str(error))
        self.built.emit()

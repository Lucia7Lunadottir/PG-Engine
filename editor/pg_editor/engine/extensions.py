"""Расширения редактора на C#: папка Editor проекта -> .pg/editor/Editor.dll -> отдельный процесс.

Отдельный процесс, чтобы ошибка или зависание расширения не уронили редактор.
"""
import hashlib
import json
from pathlib import Path
from xml.sax.saxutils import escape

from PyQt6.QtCore import QObject, QProcess, pyqtSignal

from ..core import layout
from .process import HOST
from .run_copy import running
from .scripts import ScriptBuilder

LAST_WORDS = 1500               # букв: столько текста ошибки показываем

PROJECT = """<Project>
  <!-- Создано PG Engine: расширения редактора. Этот файл можно открыть в UniPy Studio. -->
  <PropertyGroup>
    <BaseIntermediateOutputPath>../.pg/obj-editor/</BaseIntermediateOutputPath>
  </PropertyGroup>
  <Import Project="Sdk.props" Sdk="Microsoft.NET.Sdk" />
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <AssemblyName>Editor</AssemblyName>
    <OutputPath>../.pg/editor/</OutputPath>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
    <EnableDefaultItems>false</EnableDefaultItems>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="**/*.cs" />
  </ItemGroup>
  <Import Project="../.pg/Editor.props" />
  <Import Project="Sdk.targets" Sdk="Microsoft.NET.Sdk" />
</Project>
"""

ENGINE = """<Project>
  <!-- Где лежит движок на этом компьютере. Переписывается при каждой сборке. -->
  <ItemGroup>
    <Using Include="PG.Editor" />
    <Using Include="PG.UIElements" />
    <Using Include="System.Numerics" />
    <Reference Include="{folder}/PG.Editor.dll" Private="false" />
    <Reference Include="{folder}/PG.Ui.dll" Private="false" />
  </ItemGroup>
</Project>
"""

TEMPLATE = """// Расширение редактора. Собери скрипты (Ctrl+B), и наверху появится меню «Мои».
public class {name} : EditorWindow
{{
    [MenuItem("Мои/{name}")]
    static void Open() => GetWindow<{name}>("{name}");

    // Один раз, когда окно открыли. Дальше всё — событиями.
    public override void CreateGUI()
    {{
        var root = rootVisualElement;
        var count = new SliderInt("Сколько", 1, 50) {{ value = 5 }};
        var step = new Slider("Промежуток", 0.5f, 10) {{ value = 2 }};
        var result = new Label();

        var create = new Button {{ text = "Поставить кубы в ряд" }};
        create.clicked += () =>
        {{
            for (int i = 0; i < count.value; i++)
                Scene.Create("cube", $"Куб {{i + 1}}", new Vector3(i * step.value, 0.5f, 0));
            result.text = $"Готово: {{count.value}}. Отменить — Ctrl+Z.";
        }};

        count.RegisterValueChangedCallback(e => create.text = $"Поставить кубы в ряд ({{e.newValue}})");

        root.Add(count);
        root.Add(step);
        root.Add(create);
        root.Add(result);
    }}
}}
"""


def has_extensions(project):
    return any((Path(project) / "Editor").rglob("*.cs"))


def dll(project):
    return layout.library(project) / "editor/Editor.dll"


def write_project(project, host=HOST):
    """Файлы, по которым C# и UniPy Studio понимают расширения. Свой Editor.csproj не затираем."""
    project = Path(project)
    layout.library(project).mkdir(exist_ok=True)
    (project / "Editor").mkdir(exist_ok=True)
    if not (project / "Editor/Editor.csproj").exists():
        (project / "Editor/Editor.csproj").write_text(layout.rewritten(PROJECT) if layout.is_new(project) else PROJECT, encoding="utf-8")
    text = ENGINE.format(folder=escape(str(Path(host).parent), {'"': "&quot;"}))
    path = layout.library(project) / "Editor.props"
    if not path.exists() or path.read_text(encoding="utf-8") != text:
        path.write_text(text, encoding="utf-8")


def fingerprint(project, host=HOST):
    """Отпечаток исходников: тот же — собирать нечего."""
    result = hashlib.sha256()
    for path in [*sorted((Path(project) / "Editor").rglob("*.cs")), Path(project) / "Editor/Editor.csproj"]:
        if path.exists():
            result.update(f"{path}\0".encode() + path.read_bytes())
    engine = Path(host).parent / "PG.Editor.dll"
    if engine.exists():
        result.update(str(engine.stat().st_mtime_ns).encode())
    return result.hexdigest()


def trust_mark(project):
    """По этой метке узнаём расширения, которые человек уже сам собирал на этом компьютере."""
    built = dll(project)
    return fingerprint(project) + hashlib.sha256(built.read_bytes()).hexdigest() if built.exists() else ""


class ExtensionBuilder(ScriptBuilder):
    def _folder(self):
        return self.project

    def build(self, project):
        if self.busy:
            return
        self.project = Path(project)
        try:
            write_project(self.project, self.host)
            self.print = fingerprint(self.project, self.host)
            mark = layout.library(self.project) / "editor-built"
            if dll(self.project).exists() and mark.exists() and mark.read_text() == self.print:
                return self.built.emit()
        except OSError as error:
            return self._fail(str(error))
        self._run(["build", "Editor/Editor.csproj", "-c", "Release", "-v", "quiet", "--nologo", "-clp:NoSummary", "-p:RunAnalyzers=false"], self._compiled)

    def _after(self):
        (layout.library(self.project) / "editor-built").write_text(self.print)
        self.built.emit()


class ExtensionProcess(QObject):
    """Разговор с запущенными расширениями."""
    heard = pyqtSignal(dict)        # сообщение от расширений
    ended = pyqtSignal(str)         # процесс закончился сам: что он сказал напоследок (пусто — ничего)

    def __init__(self, project, host=HOST, mine=True):
        """mine — запускать и расширения проекта; иначе только встроенные окна («Свойства»)."""
        super().__init__()
        self.process, self.closing = QProcess(self), False
        self.process.readyReadStandardOutput.connect(self._read)
        self.process.finished.connect(lambda *_: self.closing or self.ended.emit(self._last_words()))
        self.process.errorOccurred.connect(lambda error: error == QProcess.ProcessError.FailedToStart and not self.closing and self.ended.emit(self.process.errorString()))
        self.process.start("dotnet", [str(running(host)), "--editor", str(dll(project)) if mine else "-", str(project)])

    def _last_words(self):
        """Конец того, что процесс написал об ошибке: например, что в системе нет нужного .NET."""
        text = bytes(self.process.readAllStandardError()).decode(errors="replace")
        return text.strip()[-LAST_WORDS:]

    def send(self, **message):
        if not self.closing:
            self.process.write(json.dumps(message).encode() + b"\n")

    def _read(self):
        while not self.closing and self.process.canReadLine():
            try:
                message = json.loads(bytes(self.process.readLine()))
            except ValueError:
                continue
            self.heard.emit(message)

    def stop(self):
        """Свой процесс: просим закончить, завис — останавливаем."""
        if self.closing:
            return
        self.closing = True
        self.process.closeWriteChannel()
        if self.process.state() != QProcess.ProcessState.NotRunning and not self.process.waitForFinished(500):
            self.process.kill()
            self.process.waitForFinished(1000)

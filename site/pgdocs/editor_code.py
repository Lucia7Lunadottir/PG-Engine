"""
Читает код редактора (editor/pg_editor) для раздела «Editor API» сайта — как Scripting API, только для Python.

Ничего не запускает: разбирает файлы модулем ast (дерево кода Python), как генератор движка читает C#.
Для каждого файла — его описание (первая строка в тройных кавычках), классы, сигналы, функции,
и для каждой функции — в каких файлах её вызывают.
"""
import ast
from dataclasses import dataclass, field
from pathlib import Path

LAYERS = {
    "core": "данные и правила без окон: документ, схема полей, файлы, перевод из Unity",
    "engine": "связь с движком C#: запуск, сообщения, сборка",
    "widgets": "поля и кнопки, из которых собраны панели (число, цвет, файл, кривая…)",
    "scene": "окно «Сцена»: камера, стрелки, выделение мышью",
    "panels": "панели редактора: «Иерархия», «Свойства», «Проект», графы…",
    "app": "главное окно: собирает панели, меню и движок вместе",
    "data": "описания компонентов и узлов (JSON)",
}


@dataclass
class Function:
    name: str
    signature: str
    summary: str
    line: int
    owner: str = ""                     # класс, если это метод

    @property
    def private(self):
        return self.name.startswith("_") and not self.name.startswith("__")

    @property
    def anchor(self):
        return f"{self.owner}.{self.name}" if self.owner else self.name


@dataclass
class Signal:
    name: str
    types: str
    note: str


@dataclass
class Class:
    name: str
    bases: list
    summary: str
    line: int
    signals: list = field(default_factory=list)
    methods: list = field(default_factory=list)


@dataclass
class Module:
    key: str                            # panels/inspector/model_contents
    summary: str
    classes: list
    functions: list

    @property
    def layer(self):
        return self.key.split("/")[0] if "/" in self.key else "app"

    @property
    def slug(self):
        return self.key.replace("/", "-")


def signature_of(node):
    """`def name(аргументы)` как в исходнике, без тела."""
    args = ast.unparse(node.args)
    returns = f" -> {ast.unparse(node.returns)}" if node.returns else ""
    return f"def {node.name}({args}){returns}"


class ModuleReader:
    """Один файл .py → Module."""

    def __init__(self, path, key):
        self.source = path.read_text(encoding="utf-8")
        self.lines = self.source.splitlines()
        self.tree = ast.parse(self.source)
        self.key = key

    def read(self):
        classes = []
        functions = []
        for node in self.tree.body:
            if isinstance(node, ast.ClassDef):
                classes.append(self._class(node))
            elif isinstance(node, (ast.FunctionDef, ast.AsyncFunctionDef)):
                functions.append(self._function(node))
        return Module(self.key, ast.get_docstring(self.tree) or "", classes, functions)

    def _function(self, node, owner=""):
        return Function(node.name, signature_of(node), ast.get_docstring(node) or "", node.lineno, owner)

    def _class(self, node):
        found = Class(node.name, [ast.unparse(base) for base in node.bases], ast.get_docstring(node) or "", node.lineno)
        for item in node.body:
            if isinstance(item, (ast.FunctionDef, ast.AsyncFunctionDef)):
                found.methods.append(self._function(item, node.name))
            elif isinstance(item, ast.Assign):
                found.signals += self._signals(item)
        return found

    def _signals(self, node):
        """`имя = pyqtSignal(str)` или `a, b = pyqtSignal(str), pyqtSignal(str)` — с комментарием в конце строки."""
        names = node.targets[0].elts if isinstance(node.targets[0], ast.Tuple) else [node.targets[0]]
        values = node.value.elts if isinstance(node.value, ast.Tuple) else [node.value]
        line = self.lines[node.lineno - 1]
        note = line.split("#", 1)[1].strip() if "#" in line else ""
        signals = []
        for name, value in zip(names, values):
            if isinstance(value, ast.Call) and ast.unparse(value.func) == "pyqtSignal" and isinstance(name, ast.Name):
                types = ", ".join(ast.unparse(arg) for arg in value.args)
                signals.append(Signal(name.id, types, note))
        return signals


class UsageIndex:
    """
    Кто вызывает функцию. По одному имени искать нельзя: `_title` есть в десятке файлов, и это разные функции.
    Поэтому файл считается вызывающим, только если он и упоминает имя, и импортирует модуль или класс владельца.
    """

    def __init__(self):
        self.used = {}                  # файл → имена, которые в нём встречаются
        self.known = {}                 # файл → что он импортирует (имена и последние части путей модулей)

    def add(self, key, tree):
        used = set()
        known = set()
        for node in ast.walk(tree):
            if isinstance(node, ast.Attribute):
                used.add(node.attr)
            elif isinstance(node, ast.Name):
                used.add(node.id)
            elif isinstance(node, ast.ImportFrom):
                known.add((node.module or "").split(".")[-1])
                known.update(alias.name for alias in node.names)
            elif isinstance(node, ast.Import):
                known.update(alias.name.split(".")[-1] for alias in node.names)
        self.used[key] = used
        self.known[key] = known

    def users(self, name, own, owners):
        """Файлы, кроме своего, где встречается name и импортируется что-то из owners (модуль, класс, сама функция)."""
        found = []
        for key, used in self.used.items():
            if key != own and name in used and self.known[key] & owners:
                found.append(key)
        return sorted(found)


class EditorCode:
    """Весь редактор: модули по слоям и индекс «кто вызывает»."""

    def __init__(self, root):
        self.root = Path(root)
        self.modules = []
        self.usage = UsageIndex()
        for path in sorted(self.root.rglob("*.py")):
            if "__pycache__" in path.parts or path.name == "__init__.py":
                continue
            key = path.relative_to(self.root).with_suffix("").as_posix()
            reader = ModuleReader(path, key)
            self.modules.append(reader.read())
            self.usage.add(key, reader.tree)

    def layers(self):
        """{слой: [Module]} в порядке LAYERS, потом остальное."""
        grouped = {}
        for module in self.modules:
            grouped.setdefault(module.layer, []).append(module)
        order = [layer for layer in LAYERS if layer in grouped] + sorted(set(grouped) - set(LAYERS))
        return {layer: grouped[layer] for layer in order}

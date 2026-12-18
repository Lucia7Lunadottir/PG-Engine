"""Сторож против спагетти: эти правила нельзя нарушить незаметно."""
import ast
from pathlib import Path

import pytest

ROOT = Path(__file__).parents[1] / "pg_editor"
FILES = sorted(ROOT.rglob("*.py"))
MAX_FILE, MAX_FUNCTION, MAX_METHODS, MAX_DEPTH = 300, 40, 25, 3

# слой -> чего ему знать нельзя
FORBIDDEN = {
    "core": ("kit", "app", "panels", "scene", "widgets", "engine", "commands"),
    "engine": ("app", "panels", "scene", "widgets", "commands"),
    "widgets": ("app", "panels", "scene", "engine", "commands"),
    "scene": ("app", "panels", "commands"),
    "panels": ("app", "scene", "engine"),
}


def imports(path):
    """Полные имена модулей, которые импортирует файл."""
    package = ["pg_editor", *path.relative_to(ROOT).parent.parts]
    for node in ast.walk(ast.parse(path.read_text())):
        if isinstance(node, ast.Import):
            yield from (name.name for name in node.names)
        elif isinstance(node, ast.ImportFrom):
            base = package[:len(package) - node.level + 1] if node.level else []
            module = ".".join(base + ([node.module] if node.module else []))
            yield module
            yield from (f"{module}.{name.name}" for name in node.names)


@pytest.mark.parametrize("path", FILES, ids=lambda path: str(path.relative_to(ROOT)))
def test_file_follows_rules(path):
    text = path.read_text()
    assert len(text.splitlines()) <= MAX_FILE, "файл слишком большой — раздели по смыслу"
    for node in ast.walk(ast.parse(text)):
        if isinstance(node, (ast.FunctionDef, ast.AsyncFunctionDef)):
            assert node.end_lineno - node.lineno < MAX_FUNCTION, f"{node.name}: функция делает слишком много"
        if isinstance(node, ast.ClassDef):
            methods = sum(isinstance(child, ast.FunctionDef) for child in node.body)
            assert methods <= MAX_METHODS, f"{node.name}: класс делает слишком много"
        if isinstance(node, ast.Global):
            pytest.fail("глобальные переменные запрещены")
    layer = path.relative_to(ROOT).parts[0]
    used = set(imports(path))
    for name in FORBIDDEN.get(layer, ()):
        assert not any(text == f"pg_editor.{name}" or text.startswith(f"pg_editor.{name}.") for text in used), \
            f"слой {layer} не должен знать про {name}"
    if layer == "core":
        assert not any("QtWidgets" in module for module in used), "ядро не должно знать про окна"


def test_inheritance_is_shallow():
    bases = {}
    for path in FILES:
        for node in ast.walk(ast.parse(path.read_text())):
            if isinstance(node, ast.ClassDef):
                bases[node.name] = [base.id for base in node.bases if isinstance(base, ast.Name)]

    def depth(name):
        return 1 + max((depth(base) for base in bases[name] if base in bases), default=0)
    deep = {base: depth(base) for base in bases if depth(base) > MAX_DEPTH}
    assert not deep, "слишком длинная цепочка наследования"


def test_guard_really_sees_imports():
    """Проверка самой проверки: относительные импорты распознаются."""
    assert "pg_editor.core.document" in set(imports(ROOT / "app/main_window.py"))
    assert "pg_editor.core.schema" in set(imports(ROOT / "core/sections.py"))
    assert "pg_editor.kit" in set(imports(ROOT / "scene/tools/ground.py"))

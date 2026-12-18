"""Переименовать компонент из своего скрипта или «Логики» — и всё, что его называет (её 12.12: «переименование нужно»).

Компонент зовётся по имени: `Mover` на объекте, событие «Mover.Jump», дорожка клипа «Lamp/Mover.Speed», сигнал Timeline,
узлы «Логики» (HasComponent, GetField — поле Component; CallOn — поле Logic). Переименовала скрипт `Mover.cs` →
`Runner.cs` в «Проекте» — объявление `struct Mover` в нём становится `struct Runner`, а ссылки едут следом: в открытой
сцене и графах — правкой документа (Ctrl+Z), в остальных файлах проекта — прямо в них. Граф `.pglogic` — то же: имя
его компонента — имя файла. Другие свои скрипты, где встречается старое имя, не трогаем — их называет «Консоль».
"""
from pathlib import Path
import re

from .assets.asset_meta import LINKING
from .assets.script_files import DECLARED
from .document import write_file
from .logic.names import name_of

FILES = (*LINKING, ".pganim", ".pglogic")           # где бывают имена компонентов
NAMED_BY = ("Component", "Logic")                   # поля узлов «Логики», где имя компонента — значение целиком
CODE = re.compile(r"^((?:[^/]+/)*)(\w+)\.([A-Z]\w*)$")      # «Mover.Jump», «Arm/Lamp/Mover.Speed»: не «Mover.cs»


def renamed(value, old, new, key=""):
    """Копия данных, где компонент old зовётся new. key — под каким ключом лежит value (поле узла, «components»)."""
    if isinstance(value, dict):
        return {(new if item_key == old and key == "components" else item_key): renamed(item_value, old, new, item_key) for item_key, item_value in value.items()}
    if isinstance(value, list):
        return [renamed(item, old, new, key) for item in value]
    if isinstance(value, str):
        if value == old and key in (*NAMED_BY, "off"):
            return new
        if (match := CODE.match(value)) and match.group(2) == old:
            return f"{match.group(1)}{new}.{match.group(3)}"
    return value


def rename_in_files(project, old, new, skip=()):
    """Файлы проекта, где компонент называется: поправить. Возвращает изменённые."""
    import json
    changed = []
    for path in Path(project).rglob("*"):
        if path.suffix not in FILES or path in skip or any(part.startswith(".") for part in path.relative_to(project).parts):
            continue
        try:
            before = json.loads(path.read_text(encoding="utf-8"))
        except (OSError, ValueError, UnicodeDecodeError):
            continue
        if (after := renamed(before, old, new)) != before:
            write_file(path, after)
            changed.append(path)
    return changed


def script_component(path, old_stem):
    """Скрипт объявляет компонент с именем своего (прежнего) файла — тогда его и переименовывают; иначе None."""
    try:
        text = Path(path).read_text(encoding="utf-8")
    except (OSError, UnicodeDecodeError):
        return None
    return old_stem if old_stem in DECLARED.findall(text) else None


def rename_declaration(path, old, new):
    """`struct Old` → `struct New` в самом скрипте (и `Old(` у его конструктора, если есть). True — поменяли."""
    text = Path(path).read_text(encoding="utf-8")
    fixed = re.sub(rf"\bstruct\s+{re.escape(old)}\b", f"struct {new}", text)
    fixed = re.sub(rf"\bpublic\s+{re.escape(old)}\s*\(", f"public {new}(", fixed)
    if fixed == text:
        return False
    Path(path).write_text(fixed, encoding="utf-8")
    return True


def mentions(project, name, skip=()):
    """Свои скрипты, где ещё встречается имя (кроме собранных из «Логики»): их человек правит сам."""
    generated = (Path(project) / "Scripts/Logic").resolve()
    found = []
    for path in Path(project).rglob("*.cs"):
        if path in skip or generated in path.resolve().parents or any(part.startswith(".") for part in path.relative_to(project).parts):
            continue
        if re.search(rf"\b{re.escape(name)}\b", path.read_text(encoding="utf-8", errors="replace")):
            found.append(path.relative_to(project).as_posix())
    return found


def names(old_path, new_path):
    """Переименованный файл → (старое имя компонента, новое) или None: .cs с таким компонентом или граф .pglogic."""
    old_path, new_path = Path(old_path), Path(new_path)
    if old_path.suffix != new_path.suffix or old_path.stem == new_path.stem:
        return None
    if new_path.suffix == ".pglogic":
        old = name_of(old_path.stem)
        new = name_of(new_path.stem)
        return (old, new) if old != new else None
    if new_path.suffix == ".cs" and script_component(new_path, old_path.stem) and re.fullmatch(r"[A-Za-z_]\w*", new_path.stem):
        return old_path.stem, new_path.stem
    return None

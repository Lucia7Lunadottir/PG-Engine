"""Переименовать интерфейс «Логики» или метод в нём — и всё, что на них ссылается (её 11.12: «переименование интерфейса
и его методов надо сейчас»).

Ссылки — узлы Implements, SendMessage, DoesImplement (поле Interface), HasComponent (поле Component), SendMessage.Method и узлы Method в графах, которые
обещают этот интерфейс. Открытые графы правятся в документе (Ctrl+Z), остальные — прямо в своих файлах .pglogic на диске.
Свои C#-скрипты не трогаем: в них имя только называем (find_in_scripts) — там его меняет человек."""
from pathlib import Path

from . import logic_files, logic_interfaces as faces
from .logic_code import name_of

USES = ("Implements", "SendMessage", "DoesImplement")


def interface_rule(old, new):
    """Правило для переименования интерфейса: узел → новые значения или None."""
    def rule(node, _siblings):
        values = node.get("values", {})
        if node.get("type") in USES and values.get("Interface") == old:
            return {**values, "Interface": new}
        if node.get("type") == "HasComponent" and values.get("Component") == old:
            return {**values, "Component": new}         # HasComponent может проверять и интерфейс
        return None
    return rule


def method_rule(face, old, new):
    """Правило для переименования метода face.old → face.new."""
    def rule(node, siblings):
        values, kind = node.get("values", {}), node.get("type")
        if kind == "SendMessage" and values.get("Interface") == face and values.get("Method") == old:
            return {**values, "Method": new}
        promised = any(s.get("type") == "Implements" and s.get("values", {}).get("Interface") == face for s in siblings)
        if kind == "Method" and promised and values.get("Name") == old:
            return {**values, "Name": new}
        return None
    return rule


def changes_in(items, rule):
    """Правки узлов документа: {id: новая запись}. siblings — узлы того же файла графа."""
    by_file = {}
    for v in items.values():
        by_file.setdefault(v.get("file", ""), []).append(v)
    found = {}
    for i, v in items.items():
        if v.get("type") != "link" and (values := rule(v, by_file[v.get("file", "")])) is not None:
            found[i] = {**v, "values": values}
    return found


def rewrite_files(project, opened, rule):
    """Графы на диске, которых нет в документе: поправить их файлы. opened — ключи открытых графов. Возвращает, сколько файлов."""
    count = 0
    for path in Path(project).rglob(f"*{logic_files.SUFFIX}"):
        key = path.relative_to(project).as_posix()
        if key in opened:
            continue
        try:
            nodes = logic_files.load(path)
        except (OSError, ValueError):
            continue
        siblings, touched = list(nodes.values()), False
        for i, v in nodes.items():
            if v.get("type") != "link" and (values := rule(v, siblings)) is not None:
                nodes[i], touched = {**v, "values": values}, True
        if touched:
            logic_files.save(path, nodes)
            count += 1
    return count


def rename_file(project, path, new):
    """Файл интерфейса → новое имя; его C# — заново, старый .cs убрать. Возвращает новый путь; None — имя занято."""
    new = name_of(new)
    target = Path(path).with_name(f"{new}{faces.SUFFIX}")
    if target.exists():
        return None
    old_code = Path(project) / faces.CODE_FOLDER / f"{name_of(Path(path).stem)}.cs"
    Path(path).rename(target)
    old_code.unlink(missing_ok=True)
    faces.compile_all(project)
    return target


def find_in_scripts(project, name):
    """Свои C#-скрипты, где встречается имя (кроме собранных из «Логики»): их человек правит сам."""
    generated = (Path(project) / faces.CODE_FOLDER).resolve()
    return [p.relative_to(project).as_posix() for p in Path(project).rglob("*.cs")
            if generated not in p.resolve().parents and name in p.read_text(encoding="utf-8", errors="replace")]

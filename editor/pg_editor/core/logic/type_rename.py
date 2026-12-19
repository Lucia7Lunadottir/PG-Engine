"""Переименовать свой тип «Логики» или значение перечисления — и всё, что на них ссылается (как interface_rename).

Ссылки на тип: переменные (Type), узлы EnumValue, Make, Split (Type), параметры и результат методов, поля других
структур. На значение перечисления — узлы EnumValue. Открытые графы правятся в документе (Ctrl+Z), остальные — в своих
файлах. Свои C#-скрипты не трогаем — find_in_scripts в interface_rename называет их, правит человек."""
from pathlib import Path

from . import types

TYPED = ("Variable", "EnumValue", "Make", "Split")


def type_rule(old, new):
    """Правило: узел → новые значения или None."""
    def rule(node, _siblings):
        values = node.get("values", {})
        kind = node.get("type")
        changed = {}
        if kind in TYPED and values.get("Type") == old:
            changed["Type"] = new
        if kind == "Method":
            params = values.get("Params")
            if isinstance(params, list) and any(isinstance(param, dict) and param.get("Type") == old for param in params):
                changed["Params"] = [{**param, "Type": new} if isinstance(param, dict) and param.get("Type") == old else param for param in params]
            if values.get("Returns") == old:
                changed["Returns"] = new
        return {**values, **changed} if changed else None
    return rule


def value_rule(enum, old, new):
    """Правило для значения перечисления enum.old → enum.new."""
    def rule(node, _siblings):
        values = node.get("values", {})
        if node.get("type") == "EnumValue" and values.get("Type") == enum and values.get("Value") == old:
            return {**values, "Value": new}
        return None
    return rule


def rename_file(project, path, new):
    """Файл типа → новое имя (старый .cs убрать), поля других структур этого типа — следом. None — имя занято."""
    old, new = Path(path).stem, types.clean(new)
    target = Path(path).with_name(f"{new}{types.SUFFIX}")
    if target.exists():
        return None
    Path(path).rename(target)
    (Path(project) / types.CODE_FOLDER / f"{types.clean(old)}.cs").unlink(missing_ok=True)
    for other in Path(project).rglob(f"*{types.SUFFIX}"):
        data = types.load(other)
        if data["kind"] in types.HAS_FIELDS and any(field["Type"] == old for field in data["fields"]):
            types.save(other, {**data, "fields": [{**field, "Type": new} if field["Type"] == old else field for field in data["fields"]]})
    types.compile_all(project)
    return target

"""Значение одного поля текстом: чтобы скопировать его и вставить в другое. Вид."""
import json
import math
import re

from . import schema

NUMBER = r"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?"


def to_text(value):
    if isinstance(value, str):
        return value
    if isinstance(value, list) and value and all(isinstance(number, (int, float)) and not isinstance(number, bool) for number in value):
        return f"Vector{len(value)}({', '.join(f'{number:g}' if isinstance(number, int) else repr(number) for number in value)})"
    return json.dumps(value, ensure_ascii=False)


def from_text(text, field):
    """Значение для этого поля или None, если текст не подходит."""
    text = text.strip()
    reader = _READERS.get(field.kind, _other)
    value = reader(text, field)
    return value if value is not None and schema.valid(value, field) else None


def _number(text, field):
    if not re.fullmatch(NUMBER, text := text.replace(",", ".")):
        return None
    value = min(field.max, max(field.min, float(text)))
    return round(value) if field.kind == "int" else value


def _vector(text, field):
    found = re.fullmatch(rf"(?:Vector\d)?\s*[(\[]?\s*({NUMBER}(?:[\s,;]+{NUMBER})*)\s*[)\]]?", text)
    numbers = [float(number) for number in re.findall(NUMBER, found[1])] if found else []
    return numbers if len(numbers) == int(field.kind[-1]) and all(map(math.isfinite, numbers)) else None


def _bool(text, _field):
    return {"true": True, "false": False}.get(text.casefold())


def _enum(text, field):
    return text if text in field.options else None


def _color(text, _field):
    return text if re.fullmatch(r"#[0-9a-fA-F]{6}(?:[0-9a-fA-F]{2})?", text) else None


def _file(text, field):
    return text if not text or text.rpartition(".")[2].lower() in field.options else None


def _other(text, field):
    if isinstance(field.default, str):
        return text
    try:
        return json.loads(text)
    except ValueError:
        return None


_READERS = {"float": _number, "int": _number, "vec2": _vector, "vec3": _vector, "bool": _bool, "enum": _enum, "color": _color, "file": _file, "sound": _file}

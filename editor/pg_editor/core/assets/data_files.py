"""Файлы данных .pgdata — наш ScriptableObject: {"format", "type": класс C#, "values": {поле: значение}}."""
import json
from pathlib import Path

from .. import schema
from ..document import write_file

SUFFIX, FORMAT = ".pgdata", 1


def make(kind):
    return {"type": kind, "values": schema.defaults(schema.DATA.get(kind, ()))}


def load(path):
    """ValueError, если файл испорчен. Поля, которых класс не знает, остаются."""
    raw = json.loads(Path(path).read_text(encoding="utf-8"))
    if not isinstance(raw, dict) or not isinstance(raw.get("type"), str) or not isinstance(raw.get("values"), dict):
        raise ValueError("bad data file")
    return {"type": raw["type"], "values": schema.fill(raw["values"], schema.DATA.get(raw["type"], ()))}


def save(path, item):
    write_file(path, {"format": FORMAT, **item})


def refresh(doc):
    """Класс получил новые поля: дописать их открытым файлам."""
    return {key: {**item, "values": schema.fill(item["values"], schema.DATA.get(item["type"], ()))} for key, item in doc.data["data"].items()}

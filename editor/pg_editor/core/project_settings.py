"""Настройки проекта: файл Settings.pgsettings. Что бывает — в data/settings.json."""
import json

from . import layout, schema
from .document import write_file

FILE = "Settings.pgsettings"


def load(project):
    """Испорченный или отсутствующий файл — обычные значения: игра важнее."""
    try:
        raw = json.loads((layout.settings(project) / FILE).read_text(encoding="utf-8")) if project else {}
    except (OSError, ValueError):
        raw = {}
    raw = raw if isinstance(raw, dict) else {}
    result = {}
    for page, fields in schema.SETTINGS.items():
        values = schema.fill(raw.get(page), fields)
        for f in fields:
            if f.kind == "enum" and values[f.name] not in f.options:
                values[f.name] = f.default
            elif f.kind == "float":
                values[f.name] = min(f.max, max(f.min, values[f.name]))
        result[page] = {f.name: values[f.name] for f in fields}
    return result


def save(project, values):
    write_file(layout.settings(project) / FILE, values)

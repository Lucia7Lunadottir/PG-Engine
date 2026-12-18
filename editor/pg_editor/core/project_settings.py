"""Настройки проекта: файл Settings.pgsettings. Что бывает — struct с [SettingsPage("project/…")] в engine/src/PG.Game/Settings."""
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
    if project and "Game" not in raw:
        raw = {**raw, "Game": _before(project)}
    result = {}
    for page, fields in schema.SETTINGS.items():
        values = schema.fill(raw.get(page), fields)
        for field in fields:
            if field.kind == "enum" and values[field.name] not in field.options:
                values[field.name] = field.default
            elif field.kind == "float":
                values[field.name] = min(field.max, max(field.min, values[field.name]))
        result[page] = {field.name: values[field.name] for field in fields}
    if project:
        result["Game"]["Name"] = result["Game"]["Name"].strip() or layout.root(project).name
    return result


def _before(project):
    """До 09.12.2026 название, автор, версия и значок лежали в файле сборки."""
    try:
        old = json.loads((layout.settings(project) / "Build.pgbuild").read_text(encoding="utf-8"))
        return {name: old[name.lower()] for name in ("Name", "Company", "Version", "Icon") if name.lower() in old}
    except (OSError, ValueError, TypeError):
        return {}


def save(project, values):
    write_file(layout.settings(project) / FILE, values)

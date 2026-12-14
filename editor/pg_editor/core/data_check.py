"""Проверка файлов data/*.json до запуска редактора (её 12.12: дописала узел в logic_nodes.json по документации —
«движок не запускается», и непонятно почему). Испорченный файл раньше ронял редактор трейсбеком в терминале.
Теперь — понятный текст: какой файл, какая строка, что не так и как обычно это чинят."""
import json
from pathlib import Path

DATA = Path(__file__).resolve().parents[1] / "data"

# частые ошибки JSON: начало английского текста Python → ключ перевода с объяснением (data_check.* в locales)
HINTS = {
    "Illegal trailing comma": "data_check.comma", "Expecting ',' delimiter": "data_check.no_comma",
    "Expecting property name enclosed in double quotes": "data_check.quotes", "Expecting value": "data_check.value",
    "Expecting ':' delimiter": "data_check.colon", "Extra data": "data_check.extra", "Unterminated string": "data_check.string",
}


def problems(folder=DATA):
    """Ошибки по всем файлам данных: [(ключ перевода, значения для format)]; пусто — всё в порядке. Окна переводят сами."""
    found = []
    for path in sorted(Path(folder).glob("*.json")):
        text = path.read_text(encoding="utf-8")
        try:
            data = json.loads(text)
        except json.JSONDecodeError as error:
            found.append(_json_error(path, text, error))
            continue
        if path.name.endswith("_nodes.json"):          # узлы Shader Graph и VFX (узлы «Логики» — уже на C#)
            found += _nodes(path, data)
    return found


def _json_error(path, text, error):
    hint = next((v for k, v in HINTS.items() if error.msg.startswith(k)), "")
    line = text.splitlines()[error.lineno - 1] if 0 < error.lineno <= len(text.splitlines()) else ""
    return "data_check.json", {"file": path.name, "line": error.lineno, "column": error.colno, "hint": hint, "raw": error.msg, "text": line.strip()}


def _nodes(path, data):
    """Узел — "Имя": {"category": …, "in": {…}, "out": {…}, "expr" или "code": "…"}."""
    found = []
    for name, spec in data.items():
        if not isinstance(spec, dict):
            found.append(("data_check.not_node", {"file": path.name, "name": name}))
        elif not isinstance(spec.get("category"), str):
            found.append(("data_check.no_category", {"file": path.name, "name": name}))
        else:
            for side in ("in", "out"):
                if not isinstance(spec.get(side, {}), dict):
                    found.append(("data_check.ports", {"file": path.name, "name": name, "side": side}))
    return found

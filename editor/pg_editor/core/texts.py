"""Переводы игры: таблицы CSV, первый столбец — key, остальные — языки. Раздел документа «texts»:
{файл: {"languages": […], "rows": ((ключ, перевод, …), …)}}. Записи неизменяемые: каждая функция возвращает новую таблицу."""
import os
from pathlib import Path

KEY = "key"
SUFFIXES = (".csv", ".tsv")


def _split(text, mark):
    """Без кавычек запятая с пробелом — часть текста: «Привет, мир». Так же читает движок (LocalizationTable.cs)."""
    lines, line, field, inside, quoted, position = [], [], "", False, False, 0

    def end_field():
        nonlocal field, quoted
        line.append(field if quoted else field.strip())
        field, quoted = "", False

    while position < len(text):
        character, following = text[position], text[position + 1:position + 2]
        if inside:
            if character == '"' and following == '"':
                field, position = field + character, position + 1
            elif character == '"' and following in (mark, "\r", "\n", ""):
                inside = False
            else:
                field += character
        elif character == '"' and not field.strip():
            inside, quoted, field = True, True, ""
        elif character == mark and (mark == "\t" or following != " "):
            end_field()
        elif character == "\n":
            end_field()
            lines.append(line)
            line = []
        elif character != "\r":
            field += character
        position += 1
    if field or line:
        end_field()
        lines.append(line)
    return [one for one in lines if any(one)]


def parse(text):
    """None — это не таблица переводов."""
    mark = "\t" if "\t" in text.partition("\n")[0] else ","
    lines = _split(text.removeprefix("﻿"), mark)
    if not lines or lines[0][0].strip().lower() != KEY:
        return None
    languages = [one.strip() for one in lines[0][1:]]
    rows = tuple((one[0].strip(), *(one[1:] + [""] * len(languages))[:len(languages)]) for one in lines[1:] if one[0].strip())
    return {"languages": languages, "rows": rows, "mark": mark}


def _quoted(value, mark):
    special = any(character in value for character in (mark, '"', "\n", "\r")) or value != value.strip()
    return '"' + value.replace('"', '""') + '"' if special else value


def write(table, newline="\n"):
    mark = table["mark"]
    return "".join(mark.join(_quoted(cell, mark) for cell in row) + newline for row in ((KEY, *table["languages"]), *table["rows"]))


def empty(languages=("Russian", "English")):
    return {"languages": list(languages), "rows": (), "mark": ","}


def _look(project):
    """Все CSV проекта, кроме скрытых папок."""
    for folder, inner, names in os.walk(project):
        inner[:] = [text for text in inner if not text.startswith(".")]
        yield from (Path(folder) / name for name in names if name.lower().endswith(SUFFIXES) and not name.startswith("."))


def files(project, folders=None):
    """Таблицы переводов проекта: {файл: таблица}. folders — смотреть только в этих папках: обойти весь большой проект долго."""
    result = {}
    if not project:
        return result
    paths = _look(project) if folders is None else (path for folder in folders for path in (Path(project) / folder).glob("*") if path.suffix.lower() in SUFFIXES)
    for path in sorted(paths):
        try:
            table = parse(path.read_bytes().decode("utf-8"))
        except (OSError, ValueError):
            continue
        if table:
            result[path.relative_to(project).as_posix()] = table
    return result


# --- вопросы --------------------------------------------------------------------------
def languages(tables):
    return list(dict.fromkeys(name for table in tables.values() for name in table["languages"] if name))


def words(tables, language):
    """{ключ: перевод}; не перевели — первый язык, где что-то есть, как в игре."""
    result = {}
    for table in tables.values():
        own = table["languages"].index(language) + 1 if language in table["languages"] else 0
        for row in table["rows"]:
            text = own and row[own] or next((cell for cell in row[1:] if cell), "")
            if text:
                result.setdefault(row[0], text)
    return result


def repeated(tables):
    """Ключи, которые встречаются больше одного раза: игра возьмёт первый."""
    seen, twice = set(), set()
    for table in tables.values():
        for row in table["rows"]:
            (twice if row[0] in seen else seen).add(row[0])
    return twice


def find(tables, key):
    """(файл, номер строки) или None."""
    return next(((file, index) for file, table in tables.items() for index, row in enumerate(table["rows"]) if row[0] == key), None)


# --- правки ------------------------------------------------------------------------------
def with_cell(table, row, column, value):
    rows = list(table["rows"])
    rows[row] = (*rows[row][:column], value, *rows[row][column + 1:])
    return {**table, "rows": tuple(rows)}


def with_key(table, key, taken=()):
    """Новая строка; имя, если занято, получает номер. Возвращает (таблица, имя)."""
    used, free, number = {row[0] for row in table["rows"]} | set(taken), key, 2
    while free in used:
        free, number = f"{key}_{number}", number + 1
    return {**table, "rows": (*table["rows"], (free, *[""] * len(table["languages"])))}, free


def without(table, rows):
    return {**table, "rows": tuple(row for index, row in enumerate(table["rows"]) if index not in rows)}


def with_language(table, name):
    if not name or name in table["languages"]:
        return table
    return {**table, "languages": [*table["languages"], name], "rows": tuple((*row, "") for row in table["rows"])}


def without_language(table, name):
    column = table["languages"].index(name) + 1
    return {**table, "languages": [x for x in table["languages"] if x != name], "rows": tuple(row[:column] + row[column + 1:] for row in table["rows"])}

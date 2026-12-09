"""Правка нескольких выделенных сразу — одно правило для старых и новых «Свойств»."""


def at(record, path):
    """Значение внутри записи по пути ключей; нет — None."""
    for key in path:
        record = record.get(key) if isinstance(record, dict) else None
    return record


def is_vector(value):
    """Несколько чисел (место, поворот), а не список событий."""
    return isinstance(value, list) and bool(value) and all(isinstance(n, (int, float)) and not isinstance(n, bool) for n in value)


def only_changed(old, new, own):
    """Изменили X у одного — у остальных тоже меняется только X, а Y и Z остаются своими."""
    return [n if n != o else mine for o, n, mine in zip(old, new, own)]

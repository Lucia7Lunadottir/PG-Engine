"""Правка нескольких выделенных сразу — одно правило для старых и новых «Свойств»."""


def at(record, path):
    """Значение внутри записи по пути ключей; нет — None."""
    for key in path:
        record = record.get(key) if isinstance(record, dict) else None
    return record


def is_vector(value):
    """Несколько чисел (место, поворот), а не список событий."""
    return isinstance(value, list) and bool(value) and all(isinstance(number, (int, float)) and not isinstance(number, bool) for number in value)


class Forced(list):
    """Вектор, у которого ось axis ввели в поле «—»: она меняется у всех, даже если число совпало с показанным."""

    def __init__(self, values, axis):
        super().__init__(values)
        self.axis = axis


def only_changed(old, new, own):
    """Изменили X у одного — у остальных тоже меняется только X, а Y и Z остаются своими."""
    forced = getattr(new, "axis", None)
    return [n if n != o or index == forced else mine for index, (o, n, mine) in enumerate(zip(old, new, own))]


def plain(value):
    """Forced — для правки; в документ ложится обычный список."""
    return list(value) if isinstance(value, Forced) else value


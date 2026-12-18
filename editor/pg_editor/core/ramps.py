"""Как что-то меняется за жизнь: кривая [[время, значение], …] и цвет [[время, "#rrggbb", прозрачность], …]. Время от 0 до 1.
Движок считает так же: engine/src/PG.Particles/Ramps.cs."""
import re


def _number(value):
    return isinstance(value, (int, float)) and not isinstance(value, bool)


def clean(value):
    """Кривая без испорченных точек, по порядку; пусто — прямая."""
    keys = [[min(1.0, max(0.0, float(key_frame[0]))), float(key_frame[1])] for key_frame in (value if isinstance(value, list) else ()) if isinstance(key_frame, list) and len(key_frame) == 2 and all(map(_number, key_frame))]
    return sorted(keys, key=lambda key_frame: key_frame[0]) or [[0.0, 1.0]]


def clean_colors(value):
    keys = [[min(1.0, max(0.0, float(key_frame[0]))), key_frame[1], min(1.0, max(0.0, float(key_frame[2])))] for key_frame in (value if isinstance(value, list) else ())
            if isinstance(key_frame, list) and len(key_frame) == 3 and _number(key_frame[0]) and _number(key_frame[2]) and isinstance(key_frame[1], str) and re.fullmatch("#[0-9a-fA-F]{6}", key_frame[1])]
    return sorted(keys, key=lambda key_frame: key_frame[0]) or [[0.0, "#ffffff", 1.0]]


def _slope(keys, position):
    def between(key_index):
        span = keys[key_index + 1][0] - keys[key_index][0]
        return (keys[key_index + 1][1] - keys[key_index][1]) / span if span > 1e-6 else 0.0
    if len(keys) < 2:
        return 0.0
    if position in (0, len(keys) - 1):
        return between(max(0, position - 1))
    before = between(position - 1)
    after = between(position)
    most = 3 * min(abs(before), abs(after))
    return 0.0 if before * after <= 0 else max(-most, min(most, (before + after) / 2))


def at(keys, time):
    if time <= keys[0][0]:
        return keys[0][1]
    for step in range(1, len(keys)):
        (a, va), (b, vb) = keys[step - 1], keys[step]
        if time <= b:
            if b - a < 1e-6:
                return vb
            fraction = (time - a) / (b - a)
            return (va * (2 * fraction ** 3 - 3 * fraction * fraction + 1) + _slope(keys, step - 1) * (b - a) * (fraction ** 3 - 2 * fraction * fraction + fraction)
                    + vb * (3 * fraction * fraction - 2 * fraction ** 3) + _slope(keys, step) * (b - a) * (fraction ** 3 - fraction * fraction))
    return keys[-1][1]


def color_at(keys, time):
    """(цвет, прозрачность) в этот момент: для нового ключа."""
    if time <= keys[0][0]:
        return keys[0][1], keys[0][2]
    for (a, ca, oa), (b, cb, ob) in zip(keys, keys[1:]):
        if time <= b:
            fraction = (time - a) / (b - a) if b > a else 1.0
            rgb = [round(int(ca[offset:offset + 2], 16) * (1 - fraction) + int(cb[offset:offset + 2], 16) * fraction) for offset in (1, 3, 5)]
            return "#" + "".join(f"{channel:02x}" for channel in rgb), oa + (ob - oa) * fraction
    return keys[-1][1], keys[-1][2]


# --- правки: каждая возвращает (новые ключи, номер выбранного) ----------------------------------
def put(keys, key):
    result = sorted([*keys, key], key=lambda key_frame: key_frame[0])
    return result, result.index(key)


def move(keys, position, time, value=None):
    """Ключ едет между соседями и не перепрыгивает их."""
    low = keys[position - 1][0] if position else 0.0
    high = keys[position + 1][0] if position + 1 < len(keys) else 1.0
    key = [round(min(high, max(low, time)), 4), *keys[position][1:]]
    if value is not None:
        key[1] = round(value, 4)
    return [*keys[:position], key, *keys[position + 1:]], position


def remove(keys, position):
    """Последний ключ остаётся."""
    return (keys, position) if len(keys) < 2 else ([*keys[:position], *keys[position + 1:]], max(0, position - 1))

"""Выделенные ключи кривых: пары (время ключа, составляющая — 0 X, 1 Y, 2 Z). Время округлено: ключ ищется по нему."""


def _t(time):
    return round(time, 4)


class KeySelection:
    def __init__(self):
        self.points = set()

    def clear(self):
        self.points = set()

    def only(self, time, part):
        self.points = {(_t(time), part)}

    def add(self, time, part):
        self.points.add((_t(time), part))

    def toggle(self, time, part):
        self.points ^= {(_t(time), part)}

    def has(self, time, part):
        return (_t(time), part) in self.points

    def has_key(self, time):
        return any(abs(t - time) < 1e-4 for t, _part in self.points)

    def times(self):
        """Выделенные ключи по времени, без повторов."""
        return sorted({t for t, _part in self.points})

    def parts_at(self, time):
        return {part for t, part in self.points if abs(t - time) < 1e-4}

    def moved(self, mapping):
        """Ключи переехали: старое время → новое."""
        self.points = {(_t(mapping.get(t, t)), part) for t, part in self.points}

    def keep(self, keys):
        """Ключей, которых больше нет, не держать."""
        alive = [k[0] for k in keys]
        self.points = {(t, part) for t, part in self.points if any(abs(t - a) < 1e-4 for a in alive)}

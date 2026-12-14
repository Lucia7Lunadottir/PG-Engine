"""Перенос выделенных ключей мышью, всех разом (как G в Graph Editor Blender). Считается от того, как ключи стояли
в начале, — поэтому дрожь мыши не копит ошибку. Невыделенных соседей ключи не перепрыгивают."""
from ...core.anim import anim_clip as ac
from .space import parts


class GroupMove:
    def __init__(self, view, merge):
        self.view = view
        self.merge = merge
        keys = view.keys
        chosen = view.selection
        self.start = {t: next(k[1] for k in keys if abs(k[0] - t) < 1e-4) for t in chosen.times()}
        self.now = {t: t for t in self.start}
        others = [k[0] for k in keys if not chosen.has_key(k[0])]
        room = ac.SAME * 1.5
        # сколько можно уехать влево и вправо, не наехав на невыделенный ключ и не выйдя из клипа
        self.left = min((t - max([o for o in others if o < t], default=-room) - room for t in self.start), default=0)
        self.right = min((min([o for o in others if o > t], default=view.length + room) - room - t for t in self.start), default=0)

    def to(self, dt, dv):
        """Сдвинуть на dt секунд и dv единиц от начала."""
        dt = min(max(dt, -self.left), self.right)
        order = sorted(self.start, reverse=dt > 0)          # вправо — с последнего, чтобы ключи не сливались по дороге
        for t in order:
            value = self.start[t]
            moved = round(t + dt, 4)
            values = list(parts(value))
            for part in self.view.selection.parts_at(t) if not isinstance(value, str) else ():     # строки только по времени
                values[part] = round(values[part] + dv, 4)
            new = values if isinstance(value, list) else value if isinstance(value, str) else values[0]
            self.view.edit.drag_key(self.view.target, self.now[t], moved, new, self.merge)
            self.now[t] = moved
        return dt

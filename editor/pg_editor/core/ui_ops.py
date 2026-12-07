"""Раскладка и действия над элементами интерфейса."""


def layout_axis(anchor, offset, size, screen):
    """(начало, размер) по одной оси. Stretch: offset — отступ с обеих сторон."""
    if anchor == "Stretch":
        return offset, max(8.0, screen - 2 * offset)
    if anchor == "Center":
        return (screen - size) / 2 + offset, size
    if anchor in ("Right", "Bottom"):
        return screen - size - offset, size
    return offset, size


def offset_axis(anchor, start, size, screen):
    """Обратно: положение на экране -> отступ от якоря."""
    if anchor == "Center":
        return start - (screen - size) / 2
    if anchor in ("Right", "Bottom"):
        return screen - size - start
    return start


def pin(doc, ids, axis, anchor):
    """Прижать к краю или центру экрана и там закрепить якорем."""
    doc.edit("edit.move", "ui", {i: {**doc.copy("ui", i), f"anchor_{axis}": anchor, axis: 0} for i in ids})


def restack(doc, ids, to_front):
    """На передний или задний план."""
    ids = [i for i, _ in doc.ordered("ui") if i in set(ids)]
    rest = [i for i, _ in doc.ordered("ui") if i not in set(ids)]
    line = rest + ids if to_front else ids + rest
    doc.edit("edit.order", "ui", {i: {**doc.copy("ui", i), "order": n} for n, i in enumerate(line)})

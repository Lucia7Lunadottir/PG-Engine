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


def local(item, box, parent):
    """Место на экране -> x, y, w, h элемента внутри родителя."""
    new = {}
    for pos, size, anchor, n in (("x", "w", "anchor_x", 0), ("y", "h", "anchor_y", 1)):
        if item[anchor] != "Stretch":           # растянутый размер задаёт родитель
            new[size] = box[2 + n]
        new[pos] = offset_axis(item[anchor], box[n] - parent[n], box[2 + n], parent[2 + n])
    return new


def anchor(doc, ids, boxes, parents, x, y):
    """Сменить якоря, не сдвинув элементы. None — эту сторону не менять."""
    changes = {}
    for i in ids:
        item = {**doc.copy("ui", i), **({"anchor_x": x} if x else {}), **({"anchor_y": y} if y else {})}
        changes[i] = {**item, **local(item, boxes[i], parents[i])}
    doc.edit("ui.anchors", "ui", changes)


def move_into(doc, ids, parent, boxes, screen, order=None):
    """Вложить в другой элемент; на экране всё остаётся на месте. order — новый порядок всех id."""
    box, changes = boxes[parent] if parent is not None else (0, 0, *screen), {}
    for i in ids:
        item = doc.copy("ui", i)
        if item["parent"] != parent:
            item |= {"parent": parent, **local(item, boxes[i], box)}
        changes[i] = item
    for n, i in enumerate(order or ()):
        changes[i] = {**changes.get(i, doc.data["ui"][i]), "order": n}
    doc.edit("edit.move", "ui", changes)


def toggle(doc, ids):
    on = not all(doc.data["ui"][i].get("active", True) for i in ids)
    doc.edit("edit.active", "ui", {i: {**doc.copy("ui", i), "active": on} for i in ids})


def restack(doc, ids, to_front):
    """На передний или задний план."""
    ids = [i for i, _ in doc.ordered("ui") if i in set(ids)]
    rest = [i for i, _ in doc.ordered("ui") if i not in set(ids)]
    line = rest + ids if to_front else ids + rest
    doc.edit("edit.order", "ui", {i: {**doc.copy("ui", i), "order": n} for n, i in enumerate(line)})

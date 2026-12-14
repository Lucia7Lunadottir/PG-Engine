"""Прилипание: край или середина элемента находит край или середину соседа."""


def _lines(boxes, axis):
    for box in boxes:
        yield box[axis]
        yield box[axis] + box[2 + axis] / 2
        yield box[axis] + box[2 + axis]


def snap(box, others, reach):
    """(сдвиг по x, сдвиг по y, направляющие). Направляющая — (ось, где)."""
    shift = [0.0, 0.0]
    guides = []
    for axis in (0, 1):
        best = None
        for mine in (box[axis], box[axis] + box[2 + axis] / 2, box[axis] + box[2 + axis]):
            for line in _lines(others, axis):
                if abs(line - mine) <= reach and (best is None or abs(line - mine) < abs(best[0])):
                    best = (line - mine, line)
        if best:
            shift[axis] = best[0]
            guides.append((axis, best[1]))
    return shift[0], shift[1], guides

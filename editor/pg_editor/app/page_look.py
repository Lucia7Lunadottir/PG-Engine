"""Открытая страница HTML глазами её окна (оно на C#: engine/src/PG.Editor/PageDesigner): что окну показать и как записать
место и размер элемента, который в нём подвинули или растянули мышью. Сама страница — app/page_model.py."""
from ..core import html_edit
from ..kit import tr

LONG = 24                       # длиннее надпись в списке элементов обрезается


def pixels(value):
    return f"{round(value)}px"


def title(element):
    """Как назвать элемент в списке: тег с именем или классом и надпись."""
    name = element["id"] and f"#{element['id']}" or "".join(f".{class_name}" for class_name in element["classes"] if not class_name.startswith("pg-"))
    text = element["text"][:LONG] + ("…" if len(element["text"]) > LONG else "")
    if html_edit.is_words(element["source"]):
        return f"«{text}»"
    return "  ".join(part for part in (element["tag"] + name, f"«{text}»" if text else "") if part)


class PageLook:
    """Что показывает окно страницы: экран, картинка, рамки элементов, строки списка, выделенный."""

    def __init__(self, model):
        self.model = model
        self.screen = (1280.0, 800.0)   # экран, под который раскладывается страница (точки страницы)

    def set_screen(self, width, height):
        """Страница делается под экран высотой 800 точек, как в игре: на других она просто крупнее."""
        self.screen = (width * 800 / height, 800.0)
        self.model.refresh()
        self.model.shown.emit()

    def state(self):
        """Всё для окна: что рисовать, рамки элементов (по номерам), строки списка, выделенный, что можно добавить."""
        from .page_model import SNIPPETS
        model = self.model
        elements = [{"box": element["box"], "parent": element["parent"], "hidden": element["hidden"], "written": element["source"][0] >= 0, "absolute": element["absolute"],
                     "row": element["row"], "bare": index > 0 and model.is_bare(index)} for index, element in enumerate(model.elements)]
        rows = []
        for index, element in enumerate(model.elements):
            if index and element["source"][0] >= 0:
                rows.append({"index": index, "parent": model.real(element["parent"]) or 0, "title": title(element), "hidden": element["hidden"]})
        chosen = model.element
        return {"version": model.version, "file": model.file, "screen": list(self.screen), "draws": model.draws, "elements": elements, "rows": rows,
                "selected": model.selected if chosen else -1, "writes": bool(chosen) and model.can_write(), "text": chosen["text"] if chosen else "",
                "snippets": [[kind, str(tr(f"page.add_{kind}"))] for kind in SNIPPETS]}


class PagePlacing:
    """Место и размер выделенного элемента страницы: рамку, которую получили мышью, превращает в стили left, top, width…"""

    def __init__(self, model):
        self.model = model

    def placed(self, box):
        """Стили нового места свободного элемента (рамка x, y, w, h): держится за те же края, что и раньше."""
        element = self.model.element
        x, y, width, height = self.model.parent_box(element)
        left, top, wide, tall = box
        said = element["css"]
        far_x = "right" in said and "left" not in said
        far_y = "bottom" in said and "top" not in said
        return {"right" if far_x else "left": pixels(x + width - (left + wide) if far_x else left - x),
                "bottom" if far_y else "top": pixels(y + height - (top + tall) if far_y else top - y)}

    def put(self, box, merge=None):
        """Поставить свободный (position: absolute) элемент в эту рамку."""
        element = self.model.element
        if element and element["absolute"]:
            self.model.set_style(self.placed(box), merge=merge)

    def resize(self, box, x, y):
        """Растянули за ручку (x, y — доли рамки: 0, 0.5 или 1): новые width и height, а у свободного — ещё и место."""
        element = self.model.element
        if not element:
            return
        values = {}
        if x != .5:
            values["width"] = pixels(box[2])
        if y != .5:
            values["height"] = pixels(box[3])
        if element["absolute"] and 0 in (x, y):
            values |= self.placed(box)
        self.model.set_style(values)

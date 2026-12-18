"""Команды пульта для дизайнера страниц HTML на вкладке «Интерфейс» (окно на C#: engine/src/PG.Editor/PageDesigner).
Правки меняют текст HTML открытой страницы через документ: Ctrl+Z работает. Стили, атрибуты и текст выделенного
элемента правит команда page_set (app/remote_inspector.py) — ею же пользуются «Свойства»."""
from .page_model import SNIPPETS
from .remote_base import RemoteError, command, edit

PLACES = ("above", "below", "into")


class PageCommands:
    @property
    def _page(self):
        """Открытая страница (app/page_model.py)."""
        return self.window.page_designer.model

    def _element(self, index):
        """Номер элемента открытой страницы; чужой — отказ."""
        index = int(index)
        if not 0 <= index < len(self._page.elements):
            raise RemoteError(f"no page element {index}")
        return index

    def _picked(self):
        if self._page.element is None:
            raise RemoteError("no page element is picked")
        return self._page

    @staticmethod
    def _box(box):
        if len(box) != 4:
            raise RemoteError("a box is [x, y, width, height]")
        return tuple(float(number) for number in box)

    @command
    def page_state(self):
        """What the page designer shows: the open page file, the screen, what to draw, boxes of elements by number, rows of the element list, the picked element, what can be added."""
        return self._page.look.state()

    @command
    def page_pick(self, index):
        """Pick a page element by its number; -1 — pick nothing. A piece the engine made itself picks the element it belongs to."""
        self._page.select(self._element(index) if int(index) > 0 else None)

    @edit
    def page_put(self, box, merge=""):
        """Put the picked free (position: absolute) element into this box of page points. merge — a label: moves with the same label are one undo."""
        self._picked().placing.put(self._box(box), merge=("page move", str(merge)) if merge else None)

    @edit
    def page_resize(self, box, x, y):
        """The picked element was stretched by a handle (x, y — 0, 0.5 or 1 of its box): writes width and height, and the place of a free element."""
        self._picked().placing.resize(self._box(box), float(x), float(y))

    @edit
    def page_move(self, index, target, where):
        """Move an element next to another one: above, below or into it (target 0 — into the page itself)."""
        if where not in PLACES:
            raise RemoteError(f"where is one of: {', '.join(PLACES)}")
        self._page.move(self._element(index), self._element(target), where)

    @edit
    def page_add(self, kind):
        """Add an element: div, row, column, text, button, img, progress, input, checkbox, range, select, scroll — into the picked block or after the picked element."""
        if kind not in SNIPPETS:
            raise RemoteError(f"no element kind {kind}: {', '.join(SNIPPETS)}")
        self._page.add(kind)

    @edit
    def page_remove(self):
        """Remove the picked element from the page."""
        self._picked().remove()

    @edit
    def page_duplicate(self):
        """Put a copy of the picked element right after it."""
        self._picked().duplicate()

    @edit
    def page_wrap(self):
        """Wrap the picked element into a new empty div."""
        self._picked().wrap()

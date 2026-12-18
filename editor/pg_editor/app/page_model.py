"""Открытая страница: текст HTML, что движок о ней рассказал, и что выделено. Правки идут через документ: Ctrl+Z работает.

Показывает её окно на C# (engine/src/PG.Editor/PageDesigner): оно берёт отсюда раскладку и список элементов (state)
и просит правки командами page_… (app/remote_pages.py). Раскладывает страницу движок — тем же кодом, что в игре (app/pages.py)."""
from PyQt6.QtCore import QObject, pyqtSignal

from ..core import html_edit
from .page_look import PageLook, PagePlacing
from .window_place import WindowPlace

SNIPPETS = {
    "div": '<div style="width: 300px; height: 200px"></div>',
    "row": '<div style="display: flex; gap: 12px"></div>',
    "column": '<div style="display: flex; flex-direction: column; gap: 12px"></div>',
    "text": "<div>Текст</div>", "button": "<button>Кнопка</button>", "img": '<img src="" style="width: 160px; height: 160px">',
    "progress": '<progress value="0.7" style="width: 300px"></progress>', "input": '<input placeholder="Имя">',
    "checkbox": '<input type="checkbox">', "range": '<input type="range" min="0" max="100" value="50">',
    "select": "<select><option>Низко</option><option selected>Средне</option><option>Высоко</option></select>",
    "scroll": '<div style="height: 240px; overflow: auto"></div>',
}


class PageDesignerLink:
    """Дизайнер страниц на вкладке «Интерфейс»: открытая страница (model) и место её окна на C# (host)."""

    def __init__(self, doc):
        self.model = PageModel(doc)
        self.host = WindowPlace()


class PageModel(QObject):
    """Данные открытой страницы интерфейса (вкладка «Интерфейс»). Текст HTML — в документе (раздел pages),
    расположение элементов считает движок: wanted просит пересчитать, laid() принимает ответ."""
    wanted = pyqtSignal(str)            # разложи эту страницу
    shown = pyqtSignal()                # пришла раскладка
    picked = pyqtSignal()               # выделили другое

    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.file = ""
        self.elements = []
        self.draws = []
        self.selected = None
        self.goal = None
        self.version = 0                # растёт с каждой раскладкой и выделением: окно не перечитывает зря
        self.look = PageLook(self)      # что показывает окно: экран, список элементов
        self.placing = PagePlacing(self)    # место и размер выделенного, когда его двигают мышью
        self.shown.connect(self._count)
        self.picked.connect(self._count)
        doc.changed.connect(lambda section, ids: section == "pages" and self.file in ids and self.refresh())

    def _count(self):
        self.version += 1

    @property
    def html(self):
        """Текст HTML открытой страницы."""
        return self.doc.data["pages"].get(self.file, {}).get("html", "")

    def open(self, file):
        """Открыть страницу (путь в проекте): забыть прежнюю раскладку и выделение, попросить новую."""
        self.file = file
        self.elements = []
        self.draws = []
        self.selected = None
        self.goal = None
        self.refresh()
        self.shown.emit()

    def refresh(self):
        """Попросить движок разложить страницу заново (сигнал wanted с текстом HTML)."""
        if self.file in self.doc.data["pages"]:
            self.wanted.emit(self.html)

    def laid(self, answer):
        """Движок ответил: где какой элемент и как рисуется. Выделение остаётся на том же элементе, если он есть."""
        old = self.element
        self.elements = answer["elements"]
        self.draws = answer["draws"]
        start = self.goal if self.goal is not None else old["source"][0] if old else None
        self.goal = None
        self.selected = next((index for index, element in enumerate(self.elements) if index and element["source"][0] == start), None) if start is not None else None
        self.shown.emit()
        self.picked.emit()

    @property
    def element(self):
        """Выделенный элемент (его место в тексте, рамка, стили) или None."""
        return self.elements[self.selected] if self.selected is not None and self.selected < len(self.elements) else None

    def real(self, index):
        """Ближайший элемент, который есть в тексте: у украшений и кусочков текста — их родитель."""
        while index > 0 and self.elements[index]["source"][0] < 0:
            index = self.elements[index]["parent"]
        return index if index > 0 else None

    def select(self, index):
        """Выделить элемент по номеру (None — снять выделение)."""
        self.selected = self.real(index) if index else None
        self.picked.emit()

    def parent_box(self, element):
        """Рамка родителя элемента — от неё считаются проценты и отступы."""
        return self.elements[max(0, element["parent"])]["box"]

    def siblings(self, index):
        """Элементы с тем же родителем, написанные в HTML (не созданные движком сами)."""
        parent = self.elements[index]["parent"]
        return [other_index for other_index, element in enumerate(self.elements) if element["parent"] == parent and element["source"][0] >= 0 and other_index != index]

    def at(self, x, y):
        """Верхний видимый элемент под точкой."""
        for index in range(len(self.elements) - 1, 0, -1):
            left, top, width, height = self.elements[index]["box"]
            if left <= x < left + width and top <= y < top + height and self._visible(index):
                return self.real(index)
        return None

    def _visible(self, index):
        """Виден ли элемент: ни он, ни его родители не спрятаны."""
        while index > 0:
            if self.elements[index]["hidden"]:
                return False
            index = self.elements[index]["parent"]
        return True

    # --- правки -------------------------------------------------------------------------
    def write(self, html, goal=None, merge=None):
        """goal — начало элемента, который выделить после правки."""
        if html != self.html:
            self.goal = goal
            self.doc.edit("page.edit", "pages", {self.file: {"html": html}}, merge=merge)

    def set_style(self, values, merge=None):
        """Поменять стили выделенного (style="…" в тексте HTML), с Ctrl+Z."""
        if self.element:
            self.write(html_edit.style(self.html, self.element, values), merge=merge)

    def set_attribute(self, name, value):
        """Поменять атрибут выделенного (пусто — убрать атрибут)."""
        if self.element:
            self.write(html_edit.attribute(self.html, self.element["source"], name, value or None))

    def set_text(self, value):
        """Поменять текст внутри выделенного."""
        if self.element:
            self.write(html_edit.words(self.html, self.element, value))

    def has_children(self, index):
        """Есть ли у элемента дети, написанные в HTML."""
        return any(element["parent"] == index and element["source"][0] >= 0 for element in self.elements)

    def is_bare(self, index):
        """Пустышка: ничего не рисует и ничего не держит."""
        element = self.elements[index]
        return element["tag"] == "div" and element["source"][0] >= 0 and not element["text"] and not self.has_children(index) and not {"background", "background-color", "background-image", "border"} & element["css"].keys()

    def can_write(self):
        """Одинокая надпись: её можно править."""
        chosen_element = self.element
        if chosen_element and html_edit.is_words(chosen_element["source"]):
            return True
        return chosen_element is not None and chosen_element["tag"] not in (*html_edit.ALONE, "select") and not any(element["parent"] == self.selected and element["tag"] != "span" for element in self.elements) and not self.has_children(self.selected)

    def remove(self):
        """Удалить выделенный элемент из текста."""
        if self.element:
            html = html_edit.remove(self.html, self.element)
            self.selected = None
            self.write(html)

    def add(self, kind):
        """Новый элемент — внутрь выделенного блока, а рядом с кнопкой или текстом — после них."""
        if not self.elements:
            return
        target = self.elements[0]
        where = "into"
        if self.element:
            box = self.element["tag"] == "div" and not (self.element["text"] and not self.has_children(self.selected))
            target = self.element
            where = "into" if box else "below"
        self.write(*html_edit.insert(self.html, target, where, SNIPPETS[kind]))

    def wrap(self):
        """Вложить выделенное в новую пустышку."""
        if self.element:
            start, _open, _close, end = self.element["source"]
            self.write(self.html[:start] + "<div>" + self.html[start:end] + "</div>" + self.html[end:], start)

    def duplicate(self):
        """Копия выделенного элемента сразу после него."""
        if self.element:
            start, _open, _close, end = self.element["source"]
            self.write(*html_edit.insert(self.html, self.element, "below", self.html[start:end]))

    def move(self, index, target, where):
        """index переставить к target (номера элементов; 0 — сама страница)."""
        done = html_edit.move(self.html, self.elements[index], self.elements[target], "into" if target == 0 else where)
        if done:
            self.write(*done)

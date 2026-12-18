"""Окно на C# настоящими виджетами Qt: процесс окон присылает дерево элементов (engine/src/PG.Ui/UiWidgets.cs), здесь — виджеты по нему.

Дерево приходит заново после каждой правки, но виджеты не строятся заново: по ключу элемента обновляется уже созданный.
Поэтому курсор в поле, фокус и прокрутка не сбиваются, а большое окно не тормозит, как картинка.
Правка в виджете уходит обратно: {"type": "set", "key", "value"} или {"type": "press", "key"}.
"""
from PyQt6 import sip
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QScrollArea, QSizePolicy, QVBoxLayout, QWidget

from ...kit import qt
from .widget_kinds import KINDS as PLAIN_KINDS
from .card_clicks import CardClicks
from .field_clicks import FieldClicks
from .widget_embed import Embed
from .widget_refs import REF_KINDS
from .widget_look import NAMES, kind, reshape, style_sheet

KINDS = {**PLAIN_KINDS, **REF_KINDS, "embed": Embed()}
NAMED_BY_TITLE = ("ball", "embed", "ramp", "gradient")      # у этих видов title — не подсказка, а имя: какой материал, какое окно, подпись кривой


class WidgetView(QScrollArea):
    said = pyqtSignal(dict)             # сообщение процессу окон, без имени окна: его добавит хозяин

    def __init__(self):
        super().__init__()
        self.setWidgetResizable(True)
        self.made = {}
        self.top = None
        self.shown = []
        self.clicks = FieldClicks(self)     # правая кнопка на поле — его меню
        self.clicks.asked.connect(lambda key: self.said.emit({"type": "field_menu", "key": key}))
        self.cards = CardClicks(self)       # правая кнопка на шапке карточки — меню её «⋮»
        self.context = None                 # старые «Свойства»: документ и папка проекта для ссылок (ставит ExtensionWindows)
        self.setStyleSheet(style_sheet())
        view = self

        def recolor(_theme):            # сменили тему — окно перекрашивается сразу
            if not sip.isdeleted(view):
                view.setStyleSheet(style_sheet())
        qt.on_theme_change(recolor)
        holder = QWidget()
        self.column = QVBoxLayout(holder)
        self.column.setContentsMargins(0, 8, 0, 8)         # шапки карточек — во всю ширину, как у старых «Свойств»
        self.column.addStretch()
        # ширина — всегда по окну, как у старых «Свойств»: длинная строка сжимает поля, а не уводит «⋮» за край прокруткой вбок
        self.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        holder.setSizePolicy(QSizePolicy.Policy.Ignored, QSizePolicy.Policy.Preferred)
        self.setWidget(holder)

    def start(self):
        """Окно показали (или процесс окон перезапустился): попросить дерево вместо картинки."""
        self.said.emit({"type": "widgets"})

    # --- дерево -> виджеты --------------------------------------------------------------------------------
    def show_tree(self, tree):
        seen = set()
        self.shown = []
        top = self._build(reshape(tree), seen)
        if top is not self.top:
            if self.top is not None:
                self.column.removeWidget(self.top)
            self.column.insertWidget(0, top)
            self.top = top
        for widget, visible in self.shown:          # показывать — когда все уже на местах: перенос к новому родителю прячет виджет
            widget.setVisible(visible)
        for key in [element_key for element_key in self.made if element_key not in seen]:          # элементов больше нет
            gone = self.made.pop(key)
            if not sip.isdeleted(gone.widget):
                gone.widget.hide()
                gone.widget.deleteLater()

    def _build(self, node, seen):
        key = node["k"]
        want = kind(node)
        seen.add(key)
        made = self.made.get(key)
        if made is None or made.kind != want or sip.isdeleted(made.widget):
            made = self.made[key] = self._make(want, key)
        self._update(made, node)
        if made.layout is not None:
            children = [self._build(child, seen) for child in node.get("n", ())]
            if children != made.children:
                for old in made.children:
                    made.layout.removeWidget(old)
                for child in children:
                    made.layout.addWidget(child)
                made.children = children
                self._arrange(made, node, children)
        self.shown.append((made.widget, not node.get("h")))
        classes = " ".join(node.get("c", ()))
        if made.widget.property("pg") != classes:          # стиль по классам элемента (STYLE)
            made.widget.setProperty("pg", classes)
            names = [NAMES[class_name] for class_name in node.get("c", ()) if class_name in NAMES]
            made.widget.setObjectName(names[0] if names else "")         # имена из style.qss: выглядит как старые «Свойства»
            made.widget.style().unpolish(made.widget)
            made.widget.style().polish(made.widget)
        made.widget.setEnabled("disabled" not in node.get("a", {}))
        if made.kind not in NAMED_BY_TITLE:         # подсказка элемента (tooltip в окне на C#): у поля — из [Tooltip] его описания
            tip = node.get("a", {}).get("title", "")
            if made.widget.toolTip() != tip:
                made.widget.setToolTip(tip)
        made.node = node
        if node.get("a", {}).get("field"):
            self.clicks.watch(made.widget, key)
        return made.widget

    def _arrange(self, made, node, children):
        classes = set(node.get("c", ()))
        layout = made.layout
        if "pg-card-title" in classes:              # шапка карточки: имя тянется, «⋮» справа; поля — с отступом, как у старых
            names = [index for index, child in enumerate(node.get("n", ())) if "pg-card-name" in child.get("c", ())]
            layout.setStretch(names[0] if names else 0, 1)
            layout.setContentsMargins(6, 3, 6, 3)
            more = next((self.made[walk_node["k"]] for walk_node in _walk_nodes(node) if "pg-more" in walk_node.get("c", ()) and walk_node["k"] in self.made), None)
            if more is not None and more.kind == "menu":
                self.cards.watch(made.widget, more)
        if "unity-foldout__content" in classes:     # у раздела (Shadows) — без своего отступа: он уже внутри карточки
            layout.setContentsMargins(*((0, 4, 0, 0) if "pg-section-content" in classes else (14, 6, 10, 10)))
            layout.setSpacing(4)
        if "st-page-body" in classes:               # страница «Настроек»: поля идут сверху подряд, а не растянуты на высоту окна
            layout.setAlignment(Qt.AlignmentFlag.AlignTop)
            layout.setSpacing(10)
        if classes & {"pg-head", "pg-layer-row", "pg-prefab"}:
            layout.setContentsMargins(10, 0, 10, 0)
        if "pg-page-main" in classes:               # элемент страницы HTML: имя тега и атрибуты — с тем же отступом от краёв, что поля в карточках
            layout.setContentsMargins(14, 0, 10, 6)
        for index, child in enumerate(children):
            mine = child.property("pg") or ""
            if "pg-add-button" in mine or "pg-texture-preview" in classes:      # кнопка «Добавить» и превью картинки — по центру
                layout.setAlignment(child, Qt.AlignmentFlag.AlignHCenter)
            if "pg-listen" in mine.split():             # ↑ ↓ ✕ у строки списка, ▶ у звука — маленькие кнопки
                child.setFixedWidth(34)
            if "st-list" in mine.split():               # «Настройки»: список страниц слева — своей ширины, прижат к верху
                child.setFixedWidth(250)
                layout.setAlignment(child, Qt.AlignmentFlag.AlignTop)
                layout.setStretch(index + 1, 1)
            if "pg-lock" in mine.split():               # замок — маленькая кнопка справа, имя слева тянется
                child.setFixedWidth(40)
                layout.setStretch(max(0, index - 1), 1)

    def _make(self, want, key):
        def tell(kind_, **values):
            self.said.emit({"type": kind_, "key": key, **values})
        return KINDS.get(want, KINDS["label"]).make(want, tell, self)

    def _update(self, made, node):
        """Значения элемента — в его виджет: как именно, знает вид (widget_kinds.py)."""
        KINDS.get(made.kind, KINDS["label"]).show(made, node, node.get("a", {}))

    # --- для тестов и подсказок ----------------------------------------------------------------------------
    def texts(self):
        """Все видимые надписи окна: подписи, кнопки, значения полей."""
        found = []
        for made in self.made.values():
            if sip.isdeleted(made.widget) or not made.widget.isVisibleTo(self):
                continue
            if made.kind in ("label", "button"):
                found.append(made.widget.text())
            elif made.kind == "line":
                found.append(made.widget.text())
        return found

    def widget_of(self, text, kind_=None):
        """Виджет с этой надписью, или поле/галочка в одной строке с такой подписью."""
        for made in self.made.values():
            if sip.isdeleted(made.widget) or made.kind not in ("label", "button") or made.widget.text() != text:
                continue
            if kind_ is None:
                return made.widget
            row = made.widget.parentWidget()
            for other in self.made.values():
                if other.kind == kind_ and not sip.isdeleted(other.widget) and other.widget.parentWidget() is row:
                    return other.widget
        return None


def _walk_nodes(node):
    """Элемент и всё, что в нём."""
    yield node
    for child in node.get("n", ()):
        yield from _walk_nodes(child)

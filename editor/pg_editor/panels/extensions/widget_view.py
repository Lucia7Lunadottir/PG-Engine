"""Окно на C# настоящими виджетами Qt: процесс окон присылает дерево элементов (engine/src/PG.Ui/UiWidgets.cs), здесь — виджеты по нему.

Дерево приходит заново после каждой правки, но виджеты не строятся заново: по ключу элемента обновляется уже созданный.
Поэтому курсор в поле, фокус и прокрутка не сбиваются, а большое окно не тормозит, как картинка.
Правка в виджете уходит обратно: {"type": "set", "key", "value"} или {"type": "press", "key"}.
"""
from PyQt6 import sip
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QScrollArea, QVBoxLayout, QWidget

from ...kit import qt
from .widget_kinds import KINDS
from .widget_look import kind, reshape, style_sheet


class WidgetView(QScrollArea):
    said = pyqtSignal(dict)             # сообщение процессу окон, без имени окна: его добавит хозяин
    drawn_wanted = pyqtSignal()         # нажали «в старых «Свойствах»»

    def __init__(self):
        super().__init__()
        self.setWidgetResizable(True)
        self.made, self.top, self.shown = {}, None, []
        self.setStyleSheet(style_sheet())
        view = self

        def recolor(_theme):            # сменили тему — окно перекрашивается сразу
            if not sip.isdeleted(view):
                view.setStyleSheet(style_sheet())
        qt.on_theme_change(recolor)
        holder = QWidget()
        self.column = QVBoxLayout(holder)
        self.column.setContentsMargins(8, 8, 8, 8)
        self.column.addStretch()
        self.setWidget(holder)

    def start(self):
        """Окно показали (или процесс окон перезапустился): попросить дерево вместо картинки."""
        self.said.emit({"type": "widgets"})

    # --- дерево -> виджеты --------------------------------------------------------------------------------
    def show_tree(self, tree):
        seen, self.shown = set(), []
        top = self._build(reshape(tree), seen)
        if top is not self.top:
            if self.top is not None:
                self.column.removeWidget(self.top)
            self.column.insertWidget(0, top)
            self.top = top
        for widget, visible in self.shown:          # показывать — когда все уже на местах: перенос к новому родителю прячет виджет
            widget.setVisible(visible)
        for key in [k for k in self.made if k not in seen]:          # элементов больше нет
            gone = self.made.pop(key)
            if not sip.isdeleted(gone.widget):
                gone.widget.hide()
                gone.widget.deleteLater()

    def _build(self, node, seen):
        key, want = node["k"], kind(node)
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
                classes = node.get("c", ())
                if "pg-card-title" in classes and children:
                    made.layout.setStretch(0, 1)            # заголовок раздела тянется, галочка и «⋮» — справа
                if "unity-foldout__content" in classes:
                    made.layout.setContentsMargins(14, 0, 0, 0)
        self.shown.append((made.widget, not node.get("h")))
        classes = " ".join(node.get("c", ()))
        if made.widget.property("pg") != classes:          # стиль по классам элемента (STYLE)
            made.widget.setProperty("pg", classes)
            made.widget.style().unpolish(made.widget)
            made.widget.style().polish(made.widget)
        made.widget.setEnabled("disabled" not in node.get("a", {}))
        made.node = node
        return made.widget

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

"""Правая кнопка на шапке карточки компонента в «Свойствах»: то же меню, что у «⋮» (сбросить, выше, ниже, копировать,
вставить, убрать, код) — у курсора (её 16.12: «правый клик по Title панели компонента ничего не делает»)."""
from PyQt6.QtCore import QEvent, QObject
from PyQt6.QtWidgets import QWidget

from .widget_refs import CardMenu


class CardClicks(QObject):
    def __init__(self, parent):
        super().__init__(parent)
        self.menus = {}                 # id виджета шапки или того, что в ней -> «⋮» этой карточки (Made)

    def watch(self, head, more):
        """Следить за шапкой и всем, что в ней (стрелка, значок, имя): правая кнопка где угодно на ней — меню карточки."""
        for one in (head, *head.findChildren(QWidget)):
            if id(one) not in self.menus:
                one.installEventFilter(self)
                one.destroyed.connect(lambda _=None, gone=id(one): self.menus.pop(gone, None))
            self.menus[id(one)] = more

    def eventFilter(self, watched, event):
        more = self.menus.get(id(watched))
        if event.type() != QEvent.Type.ContextMenu or more is None or not more.items:
            return False
        CardMenu.build(more).exec(event.globalPos())
        return True

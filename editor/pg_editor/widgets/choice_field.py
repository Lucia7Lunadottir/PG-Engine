"""Поле-выбор с подсказками: список из графа, проекта или компонентов, но писать своё можно (core/logic/choices.py).
Значения, которого нет в списке, поле подчёркивает красным: опечатка видна сразу, а не ошибкой C# после сборки."""
from ..core.logic import choices as logic_choices
from ..kit import qt, tr
from .fields import FieldEditor
from .search_combo import SearchCombo


class _Box(SearchCombo):
    """Список с поиском (печатаешь — остаются строки с этими буквами в любом месте: её 12.12, «HasComponent — чисто
    Dropdown»). Строится заново, когда его открывают или начинают печатать: переменную только что добавили — она уже там."""

    def __init__(self, fill):
        super().__init__()
        self.fill = fill

    def showPopup(self):
        self.fill()
        super().showPopup()

    def focusInEvent(self, event):
        self.fill()                             # подсказки при печати берутся из этого же списка
        super().focusInEvent(event)

    def _back(self):
        """Своё имя оставляем: компонент из нового скрипта появится в списке только после сборки."""


class ChoiceEditor(FieldEditor):
    def build(self):
        self.context = None
        self.value = ""
        self.box = _Box(self._fill)
        self.box.textActivated.connect(self._chosen)
        self.box.picked.connect(lambda row: self._chosen(self.box.itemText(row)))
        self.box.lineEdit().editingFinished.connect(lambda: self._chosen(self.box.currentText()))
        self.row.addWidget(self.box)

    def attach(self, context):
        self.context = context

    def known(self):
        context = self.context
        if context is None or context.item_id is None or context.section != "logic":
            return []
        return logic_choices.options(self.field.source, context.doc, context.item_id, context.project)

    def _fill(self):
        text = self.box.currentText()
        known = self.known()
        if known == [self.box.itemText(index) for index in range(self.box.count())]:
            # список тот же — не трогать: открытый список при возврате фокуса перестраивался, и выбранная строка
            # сбрасывалась на первую (её 12.12: «в старых свойствах сломались все Dropdown»)
            self.box.lineEdit().setPlaceholderText("" if known else self._empty_hint())
            return
        self.box.blockSignals(True)
        self.box.clear()
        self.box.addItems(known)
        # выбрать не из чего — сказать, откуда это берётся (её 12.12: «Make — список ничего не показывает»)
        self.box.lineEdit().setPlaceholderText("" if known else self._empty_hint())
        self.box.setEditText(text)
        self.box.blockSignals(False)

    def _empty_hint(self):
        source = self.field.source.partition(":")[0]
        key = f"choice.empty.{source}"
        text = str(tr(key))
        return str(tr("choice.empty")) if text == key else text

    def _chosen(self, text):
        text = text.strip()
        if text != self.value:
            self.value = text
            self.edited.emit(text)
        self._mark()

    def set_value(self, value):
        self.value = str(value or "")
        if not self.value:
            self._fill()                        # пустое поле — сразу видно подсказку, без щелчка
        self.box.blockSignals(True)
        self.box.setEditText(self.value)
        self.box.blockSignals(False)
        self._mark()

    def _mark(self):
        """Красная рамка — такого нет в списке (переменной, метода, компонента)."""
        known = self.known()
        unknown = bool(self.value) and bool(self.context) and self.value not in known
        self.box.setStyleSheet(f"QComboBox {{ border: 2px solid {qt.theme_color('red').name()}; }}" if unknown else "")
        self.box.setToolTip(str(self.field.tip) if not unknown else f"«{self.value}» — нет такого. {self.field.tip}")

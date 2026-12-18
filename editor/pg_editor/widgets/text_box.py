"""Многострочное поле текста (её 12.12: «у TextField нет многострочности — у компонента Text и узла Log»).

То же, что QLineEdit для StrEditor: text(), setText(), сигнал editingFinished. Enter — новая строка; сохранить —
Ctrl+Enter или уйти с поля (как в Unity у поля с [TextArea]). Высота — по тексту, от двух строк до восьми, дальше прокрутка."""
from PyQt6 import sip
from PyQt6.QtCore import Qt, QTimer, pyqtSignal
from PyQt6.QtWidgets import QPlainTextEdit

FEWEST = 2
MOST = 8


class TextBox(QPlainTextEdit):
    editingFinished = pyqtSignal()

    def __init__(self):
        super().__init__()
        self.setTabChangesFocus(True)           # Tab — к следующему полю, а не символ табуляции
        self.setLineWrapMode(QPlainTextEdit.LineWrapMode.WidgetWidth)
        self.document().contentsChanged.connect(self._fit)
        self._fit()

    def text(self):
        return self.toPlainText()

    def setText(self, text):
        if text != self.toPlainText():
            self.setPlainText(text)

    def _fit(self):
        rows = min(MOST, max(FEWEST, self.document().size().height() or 1))     # строки с переносами по ширине
        margins = self.contentsMargins().top() + self.contentsMargins().bottom() + 2 * self.document().documentMargin()
        height = int(rows * self.fontMetrics().lineSpacing() + margins + 2)
        if height != self.height():             # та же высота — не трогать: иначе resizeEvent → _fit по кругу
            self.setFixedHeight(height)

    def resizeEvent(self, event):
        super().resizeEvent(event)
        if event.size().width() != event.oldSize().width():
            # строки перенеслись по-новому — но не внутри этой же перестройки панели: высота поля меняет её ширину
            # (полоса прокрутки), и пересчёт шёл бы по кругу, пока Qt не упадёт
            QTimer.singleShot(0, lambda: sip.isdeleted(self) or self._fit())

    def keyPressEvent(self, event):
        if event.key() in (Qt.Key.Key_Return, Qt.Key.Key_Enter) and event.modifiers() & Qt.KeyboardModifier.ControlModifier:
            self.editingFinished.emit()
            return
        super().keyPressEvent(event)

    def focusOutEvent(self, event):
        super().focusOutEvent(event)
        self.editingFinished.emit()

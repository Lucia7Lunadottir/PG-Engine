"""Выпадающий список, который не меняется от колеса мыши: панель прокручивают, а выбор остаётся.
Её 10.12: тип действия Move сам стал «Кнопкой» — так бывает, когда колесо прошло над списком."""
from PyQt6.QtWidgets import QComboBox


class SafeCombo(QComboBox):
    def wheelEvent(self, event):
        event.ignore()          # колесо уходит панели: она прокручивается

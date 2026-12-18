"""Окно выбора с поиском (её 14.12: «для типов нужен поиск»): строка «Поиск» над списком, буквы в любом месте."""
from PyQt6.QtCore import Qt
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from pg_editor.widgets.search_combo import SearchCombo

APP = QApplication.instance() or QApplication([])


def combo_with(names):
    box = SearchCombo()
    box.addItems(names)
    box.show()
    return box


def test_typing_keeps_rows_with_these_letters_and_enter_picks():
    box = combo_with(["float", "Object", "Director", "Light", "AudioSource", "Animator"])
    picked = []
    box.picked.connect(picked.append)
    box.showPopup()
    popup = box.popup
    QTest.keyClicks(popup.search, "dir")
    shown = [popup.list.item(index).text() for index in range(popup.list.count())]
    assert shown == ["Director"]
    QTest.keyClick(popup.search, Qt.Key.Key_Return)
    assert box.currentText() == "Director" and picked == [2]


def test_arrows_move_and_current_is_selected_on_open():
    box = combo_with(["float", "Object", "Director", "Light"])
    box.setCurrentIndex(1)
    box.showPopup()
    popup = box.popup
    assert popup.list.currentItem().text() == "Object"              # открылось на выбранном
    QTest.keyClick(popup.search, Qt.Key.Key_Down)
    QTest.keyClick(popup.search, Qt.Key.Key_Return)
    assert box.currentText() == "Director"
    box.showPopup()
    QTest.keyClicks(box.popup.search, "zzz")
    assert box.popup.list.count() == 0
    QTest.keyClick(box.popup.search, Qt.Key.Key_Return)              # нечего выбирать — ничего не меняется
    assert box.currentText() == "Director"

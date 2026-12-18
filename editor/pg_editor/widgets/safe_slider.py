"""Ползунок, который колесо мыши не двигает, пока в него не щёлкнули: «Свойства» прокручивают колесом, и значения под курсором
не должны тихо меняться (её 10.12: Damping и Inertia хвоста сами стали 0, Radius 0.52, ветер −0.2 — всё шагами колеса)."""
from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import QSlider


class SafeSlider(QSlider):
    def __init__(self, orientation=Qt.Orientation.Horizontal):
        super().__init__(orientation)
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)     # щелчок даёт фокус — тогда и колесо его

    def wheelEvent(self, event):
        if self.hasFocus():
            super().wheelEvent(event)
        else:
            event.ignore()          # колесо уходит панели: она прокручивается

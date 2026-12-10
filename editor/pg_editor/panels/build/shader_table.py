"""Табличка сборки шейдеров: шейдеры и их варианты — всего, прошло, осталось (её просьба 10.12).
Числа присылает игра при проверке (ShaderProgress.cs), окно сборки только показывает."""
from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import QFrame, QGridLayout, QLabel

from ...kit import call, tr

ROWS, COLUMNS = ("shaders", "variants"), ("total", "passed", "left")


class ShaderTable(QFrame):
    def __init__(self):
        super().__init__()
        self.setObjectName("card")
        grid = QGridLayout(self)
        grid.setContentsMargins(14, 10, 14, 10)
        grid.setHorizontalSpacing(28)
        grid.setVerticalSpacing(6)
        for column, key in enumerate(COLUMNS, 1):
            head = QLabel()
            call(head.setText, tr(f"build.shaders_{key}"))
            grid.addWidget(head, 0, column, Qt.AlignmentFlag.AlignRight)
        self.cells = {}
        for row, name in enumerate(ROWS, 1):
            title = QLabel()
            call(title.setText, tr(f"build.shaders_{name}"))
            grid.addWidget(title, row, 0)
            for column, key in enumerate(COLUMNS, 1):
                self.cells[name, key] = cell = QLabel("—")
                cell.setAlignment(Qt.AlignmentFlag.AlignRight)
                grid.addWidget(cell, row, column)
        self.note = QLabel()
        self.note.setWordWrap(True)
        grid.addWidget(self.note, 3, 0, 1, len(COLUMNS) + 1)
        self.hide()

    def show_counts(self, counts):
        """counts: passed, total — шейдеры; done, variants — варианты; exact — «всего» по прошлой сборке."""
        rough = "" if counts["exact"] else "≈ "
        for name, (passed, total) in (("shaders", (counts["passed"], counts["total"])), ("variants", (counts["done"], counts["variants"]))):
            for key, value in (("total", total), ("passed", passed), ("left", max(total - passed, 0))):
                self.cells[name, key].setText(f"{rough if key != 'passed' else ''}{value}")
        self.note.setText("" if counts["exact"] else str(tr("build.shaders_rough")))
        self.note.setVisible(not counts["exact"])
        self.show()

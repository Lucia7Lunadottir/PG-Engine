"""Код C# с подсветкой: посмотреть, не открывая редактор кода."""
import re

from PyQt6.QtGui import QFont, QSyntaxHighlighter, QTextCharFormat
from PyQt6.QtWidgets import QPlainTextEdit

from ..kit import qt

WORDS = ("public private internal protected static partial struct class record interface enum namespace using void float int bool string var new return if else for "
         "foreach while do switch case break continue in ref out readonly const this null true false is as async await get set init override virtual abstract sealed").split()
# что раскрасить: (выражение, цвет темы); позже — главнее
RULES = [(re.compile(rf"\b(?:{'|'.join(WORDS)})\b"), "accent"), (re.compile(r"\b[A-Z]\w*\b"), "yellow"), (re.compile(r"\b\d[\d.]*f?\b"), "green"),
         (re.compile(r"\[\w.]+(?:\([^)]*\))?\]"), "subtext"), (re.compile(r'"[^"]*"'), "green"), (re.compile(r"//.*"), "surface2")]
LIMIT = 200_000


class _Highlighter(QSyntaxHighlighter):
    def highlightBlock(self, text):
        for pattern, role in RULES:
            look = QTextCharFormat()
            look.setForeground(qt.text_color(role))
            for found in pattern.finditer(text):
                self.setFormat(found.start(), found.end() - found.start(), look)


class CodeView(QPlainTextEdit):
    def __init__(self, text):
        super().__init__()
        self.setReadOnly(True)
        self.setLineWrapMode(QPlainTextEdit.LineWrapMode.NoWrap)
        font = QFont("monospace")
        font.setStyleHint(QFont.StyleHint.Monospace)
        self.setFont(font)
        self.colors = _Highlighter(self.document())
        self.setPlainText(text[:LIMIT])

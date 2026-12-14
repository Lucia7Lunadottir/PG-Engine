"""Микшер: громкость и эффекты групп. Всё слышно сразу, пока идёт игра."""
from PyQt6.QtCore import QTimer, Qt
from PyQt6.QtWidgets import QHBoxLayout, QInputDialog, QPushButton, QScrollArea, QVBoxLayout, QWidget

from ...core import audio_mixer as mix
from ...kit import call, tr
from .strip import Strip


class MixerPanel(QWidget):
    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.session = None
        self.strips = {}
        page = QWidget()
        self.row = QHBoxLayout()
        add = QPushButton()
        call(add.setText, tr("mixer.new"))
        add.clicked.connect(self._new)
        tail = QVBoxLayout()
        tail.addWidget(add)
        tail.addStretch()
        line = QHBoxLayout(page)
        line.setContentsMargins(10, 8, 10, 8)
        line.setSpacing(10)
        line.addLayout(self.row)
        line.addLayout(tail)
        line.addStretch()
        self.row.setSpacing(10)
        scroll = QScrollArea()
        scroll.setWidgetResizable(True)
        scroll.setVerticalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAsNeeded)
        scroll.setWidget(page)
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.addWidget(scroll)
        doc.changed.connect(lambda section, _ids: section == "mixer" and self.refresh())
        doc.loaded.connect(self.refresh)

    def refresh(self):
        groups = self.doc.data["mixer"]
        names = mix.names(groups)
        if list(self.strips) != names:
            for strip in self.strips.values():
                self.row.removeWidget(strip)
                strip.hide()
                strip.deleteLater()
            self.strips = {name: Strip(self.doc, name) for name in names}
            for strip in self.strips.values():
                self.row.addWidget(strip)
        for strip in self.strips.values():
            strip.refresh()

    def _new(self):
        name, ok = QInputDialog.getText(self, str(tr("mixer.new")), str(tr("mixer.name")))
        if ok and name.strip():
            mix.add(self.doc, name.strip())

    # --- полоски громкости ----------------------------------------------------------------
    def use(self, session):
        """Игра запустилась; None — остановилась."""
        if session is self.session:
            return
        self.session = session
        self._levels({"levels": {}})
        if session:
            session.levels.connect(self._levels)
            session.ready.connect(lambda _device: QTimer.singleShot(0, self._ask))

    def _ask(self):
        if self.session:
            self.session.send(type="sound", meters=self.isVisible())

    def showEvent(self, e):
        super().showEvent(e)
        self._ask()

    def hideEvent(self, e):
        super().hideEvent(e)
        self._ask()

    def _levels(self, message):
        for name, strip in self.strips.items():
            strip.meter.show_level(message["levels"].get(name, 0.0))

"""Окно «Сборка»: игра, которая запускается без редактора."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QButtonGroup, QCheckBox, QComboBox, QDialog, QFileDialog, QFormLayout, QHBoxLayout, QLabel, QLineEdit, QProgressBar, QPushButton, QVBoxLayout

from ...core import build_settings as settings
from ...kit import call, tr
from .icon_button import IconButton
from .scene_list import SceneList


class BuildWindow(QDialog):
    changed = pyqtSignal(dict)
    build_wanted = pyqtSignal(bool)         # запустить потом?
    stop_wanted = pyqtSignal()
    folder_wanted = pyqtSignal()

    def __init__(self, values, scenes, project, bring, parent=None):
        """bring(файл) -> он же внутри проекта: для значка."""
        super().__init__(parent)
        self.values = dict(values)
        call(self.setWindowTitle, tr("build.title"))
        self.resize(640, 760)
        self.name, self.company, self.version, self.folder = (QLineEdit(values[k]) for k in ("name", "company", "version", "folder"))
        self.icon, self.scenes, self.sizes = IconButton(project, values["icon"], bring), SceneList(), QComboBox()
        self.boxes = {key: QCheckBox() for key in ("fullscreen", "background", "vsync", "protect")}
        self.bar, self.status = QProgressBar(), QLabel()
        column = QVBoxLayout(self)
        column.setContentsMargins(20, 18, 20, 18)
        column.setSpacing(12)
        column.addLayout(self._targets())
        column.addLayout(self._form())
        column.addWidget(self._title("build.scenes"))
        column.addWidget(self.scenes, 1)
        self.status.setWordWrap(True)
        self.status.setTextInteractionFlags(Qt.TextInteractionFlag.TextSelectableByMouse)
        column.addWidget(self.status)
        self.bar.setRange(0, 1000)
        self.bar.setTextVisible(False)
        self.bar.hide()
        column.addWidget(self.bar)
        column.addLayout(self._buttons())
        self.scenes.show_scenes(values["scenes"], scenes)
        self._connect()
        self.show_state(False)

    @staticmethod
    def _title(key):
        label = QLabel()
        label.setObjectName("title")
        call(label.setText, tr(key))
        return label

    # --- из чего состоит -----------------------------------------------------------------
    def _targets(self):
        row, self.targets = QHBoxLayout(), QButtonGroup(self)
        for n, target in enumerate(settings.TARGETS):
            button = QPushButton()
            button.setCheckable(True)
            button.setMinimumHeight(44)
            button.setChecked(target == self.values["target"])
            call(button.setText, tr(f"build.{target}"))
            self.targets.addButton(button, n)
            row.addWidget(button)
        return row

    def _form(self):
        """Слева значок, справа как игра называется; ниже — всё остальное."""
        column, top, names, rest, place, browse = QVBoxLayout(), QHBoxLayout(), QFormLayout(), QFormLayout(), QHBoxLayout(), QPushButton("…")
        browse.clicked.connect(self._browse)
        place.addWidget(self.folder, 1)
        place.addWidget(browse)
        for w, h in settings.SIZES:
            self.sizes.addItem(f"{w} × {h}", (w, h))
        size = (self.values["width"], self.values["height"])
        self.sizes.setCurrentIndex(settings.SIZES.index(size) if size in settings.SIZES else 2)
        for form, rows in ((names, (("build.name", self.name), ("build.company", self.company), ("build.version", self.version))), (rest, (("build.folder", place), ("build.size", self.sizes)))):
            form.setVerticalSpacing(10)
            for key, widget in rows:
                label = QLabel()
                call(label.setText, tr(key))
                form.addRow(label, widget)
        top.setSpacing(16)
        top.addWidget(self.icon)
        top.addLayout(names, 1)
        column.setSpacing(12)
        column.addLayout(top)
        column.addLayout(rest)
        for key, box in self.boxes.items():
            call(box.setText, tr(f"build.{key}"))
            call(box.setToolTip, tr(f"build.{key}_tip"))
            box.setChecked(self.values[key])
            column.addWidget(box)
        return column

    def _buttons(self):
        row = QHBoxLayout()
        self.open, self.stop, self.only, self.run = (QPushButton() for _ in range(4))
        for button, key in ((self.open, "build.open"), (self.stop, "build.stop"), (self.only, "build.build"), (self.run, "build.run")):
            call(button.setText, tr(key))
            button.setMinimumHeight(36)
        self.run.setDefault(True)
        self.open.clicked.connect(lambda: self.folder_wanted.emit())
        self.stop.clicked.connect(lambda: self.stop_wanted.emit())
        self.only.clicked.connect(lambda: self.build_wanted.emit(False))
        self.run.clicked.connect(lambda: self.build_wanted.emit(True))
        row.addWidget(self.open)
        row.addStretch()
        for button in (self.stop, self.only, self.run):
            row.addWidget(button)
        return row

    def _connect(self):
        for line in (self.name, self.company, self.version, self.folder):
            line.editingFinished.connect(self._edited)
        self.scenes.edited.connect(self._edited)
        self.icon.edited.connect(lambda _file: self._edited())
        self.targets.idClicked.connect(lambda _n: self._edited())
        self.sizes.activated.connect(lambda _n: self._edited())
        for box in self.boxes.values():
            box.clicked.connect(lambda _on: self._edited())

    # --- правки --------------------------------------------------------------------------------
    def _browse(self):
        if folder := QFileDialog.getExistingDirectory(self, str(tr("build.folder")), self.folder.text()):
            self.folder.setText(folder)
            self._edited()

    def _edited(self):
        w, h = self.sizes.currentData()
        self.values = {**self.values, "name": self.name.text().strip() or self.values["name"], "company": self.company.text().strip(), "version": self.version.text().strip() or "1.0",
                       "icon": self.icon.file, "folder": self.folder.text().strip() or self.values["folder"], "scenes": self.scenes.chosen(), "target": settings.TARGETS[self.targets.checkedId()],
                       "width": w, "height": h, **{key: box.isChecked() for key, box in self.boxes.items()}}
        self.show_state(False)
        self.changed.emit(self.values)

    # --- что происходит --------------------------------------------------------------------------
    def show_state(self, busy):
        ready = bool(self.values["scenes"]) and not busy
        self.only.setEnabled(ready)
        self.run.setEnabled(ready and self.values["target"] == settings.LINUX)
        self.stop.setVisible(busy)
        self.bar.setVisible(busy)
        self.open.setEnabled(not busy and settings.place(self.values).is_dir())

    def show_step(self, key, part):
        self.show_state(True)
        self.status.setText(str(tr(f"build.step_{key}")))
        self.bar.setValue(round(part * 1000))

    def show_end(self, text):
        self.show_state(False)
        self.status.setText(text)

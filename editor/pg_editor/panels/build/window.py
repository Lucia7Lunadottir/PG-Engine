"""Окно «Сборка»: слева профили, справа настройки выбранного. Название, значок и версия — в окне «Настройки»."""
from PyQt6.QtCore import QTimer, pyqtSignal
from PyQt6.QtWidgets import QButtonGroup, QCheckBox, QComboBox, QDialog, QFileDialog, QFormLayout, QHBoxLayout, QLabel, QLineEdit, QProgressBar, QPushButton, QVBoxLayout

from ...core import build_settings as settings
from ...kit import call, tr
from .graphics_list import GraphicsList
from .profile_list import ProfileList
from .scene_list import SceneList
from .shader_table import ShaderTable


class BuildWindow(QDialog):
    changed = pyqtSignal(list, int)         # профили, номер выбранного
    build_wanted = pyqtSignal(bool)         # запустить потом?
    stop_wanted = pyqtSignal()
    folder_wanted = pyqtSignal()
    settings_wanted = pyqtSignal()          # название, значок, версия

    def __init__(self, profiles, active, game, known, parent=None):
        """game — название, автор, версия, значок; known — все сцены проекта."""
        super().__init__(parent)
        self.profiles, self.active, self.game, self.known = [dict(p) for p in profiles], active, game, known
        call(self.setWindowTitle, tr("build.title"))
        self.resize(900, 720)
        self.list, self.about = ProfileList(), QLabel()
        self.folder, self.defines, self.scenes, self.sizes = QLineEdit(), QLineEdit(), SceneList(), QComboBox()
        self.ffmpeg = QLineEdit()
        self.boxes = {key: QCheckBox() for key in ("fullscreen", "background", "vsync", "protect", "strip")}
        self.graphics = GraphicsList()
        self.bar, self.status, self.shaders = QProgressBar(), QLabel(), ShaderTable()
        outer, columns = QVBoxLayout(self), QHBoxLayout()
        outer.setContentsMargins(20, 18, 20, 18)
        outer.setSpacing(14)
        columns.setSpacing(20)
        outer.addLayout(self._top())
        self.list.setFixedWidth(230)
        columns.addWidget(self.list)
        columns.addLayout(self._profile(), 1)
        outer.addLayout(columns, 1)
        self.status.setWordWrap(True)
        self.status.setTextInteractionFlags(self.status.textInteractionFlags() | self.status.textInteractionFlags().TextSelectableByMouse)
        self.bar.setRange(0, 1000)
        self.bar.setFormat("%p%")              # её просьба 10.12: проценты на полосе
        self.bar.hide()
        for widget in (self.status, self.bar, self.shaders):
            outer.addWidget(widget)
        outer.addLayout(self._buttons())
        self._connect()
        self.show_game(game)
        self._show_profiles()

    @property
    def values(self):
        """Всё для сборки: игра и выбранный профиль."""
        return {**self.game, **self.profiles[self.active]}

    # --- из чего состоит -----------------------------------------------------------------
    @staticmethod
    def _label(key, look=""):
        label = QLabel()
        label.setObjectName(look)
        label.setWordWrap(bool(look))
        call(label.setText, tr(key))
        return label

    def _top(self):
        row, change = QHBoxLayout(), QPushButton()
        self.about.setObjectName("cardTitle")
        call(change.setText, tr("build.game"))
        change.clicked.connect(lambda: self.settings_wanted.emit())
        row.addWidget(self.about, 1)
        row.addWidget(change)
        return row

    def _profile(self):
        column, form, place, browse = QVBoxLayout(), QFormLayout(), QHBoxLayout(), QPushButton("…")
        column.setSpacing(12)
        column.addLayout(self._targets())
        browse.clicked.connect(self._browse)
        place.addWidget(self.folder, 1)
        place.addWidget(browse)
        for w, h in settings.SIZES:
            self.sizes.addItem(f"{w} × {h}", (w, h))
        form.setVerticalSpacing(10)
        call(self.defines.setPlaceholderText, tr("build.defines_example"))
        video, pick = QHBoxLayout(), QPushButton("…")
        pick.clicked.connect(self._browse_ffmpeg)
        video.addWidget(self.ffmpeg, 1)
        video.addWidget(pick)
        call(self.ffmpeg.setToolTip, tr("build.ffmpeg_tip"))
        for key, widget in (("build.defines", self.defines), ("build.folder", place), ("build.size", self.sizes), ("build.graphics", self.graphics), ("build.ffmpeg", video)):
            form.addRow(self._label(key), widget)
        column.addWidget(self._label("build.defines_hint", "hint"))
        column.addLayout(form)
        for key, box in self.boxes.items():
            call(box.setText, tr(f"build.{key}"))
            call(box.setToolTip, tr(f"build.{key}_tip"))
            column.addWidget(box)
        column.addWidget(self._label("build.scenes"))
        column.addWidget(self.scenes, 1)
        return column

    def _targets(self):
        row, self.targets = QHBoxLayout(), QButtonGroup(self)
        for n, target in enumerate(settings.TARGETS):
            button = QPushButton()
            button.setCheckable(True)
            button.setMinimumHeight(40)
            call(button.setText, tr(f"build.{target}"))
            self.targets.addButton(button, n)
            row.addWidget(button)
        return row

    def _buttons(self):
        row = QHBoxLayout()
        self.open, self.stop, self.only, self.run = (QPushButton() for _ in range(4))
        for button, key in ((self.open, "build.open"), (self.stop, "build.stop"), (self.only, "build.build"), (self.run, "build.run")):
            call(button.setText, tr(key))
            button.setMinimumHeight(36)
            button.setAutoDefault(False)        # Enter в поле не должен начинать сборку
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
        for line in (self.folder, self.defines, self.ffmpeg):
            line.editingFinished.connect(self._edited)
        self.scenes.edited.connect(self._edited)
        self.targets.idClicked.connect(lambda _n: self._edited())
        self.sizes.activated.connect(lambda _n: self._edited())
        self.graphics.changed.connect(lambda _order, _auto: self._edited())
        for box in self.boxes.values():
            box.clicked.connect(lambda _on: self._edited())
        self.list.chosen.connect(self._choose)
        self.list.added.connect(self._add)
        self.list.removed.connect(self._remove)
        # чуть позже: список ещё занят полем, в котором писали имя
        self.list.renamed.connect(lambda row, title: QTimer.singleShot(0, lambda: self._rename(row, title)))

    # --- что показано ----------------------------------------------------------------------------
    def show_game(self, game):
        self.game = game
        self.about.setText("   ·   ".join(t for t in (game["name"], game["version"], game["company"]) if t))

    def _show_profiles(self):
        self.list.show_profiles([p["title"] for p in self.profiles], self.active)
        self._show_profile()

    def _show_profile(self):
        values, size = self.values, (self.values["width"], self.values["height"])
        self.folder.setText(values["folder"])
        self.defines.setText(values["defines"])
        self.ffmpeg.setText(values.get("ffmpeg", ""))
        self.targets.button(settings.TARGETS.index(values["target"])).setChecked(True)
        self.sizes.setCurrentIndex(settings.SIZES.index(size) if size in settings.SIZES else 2)
        for key, box in self.boxes.items():
            box.setChecked(values[key])
        self.graphics.show_values(values)
        self.scenes.show_scenes(values["scenes"], self.known)
        self.show_state(False)

    # --- правки --------------------------------------------------------------------------------
    def _browse(self):
        if folder := QFileDialog.getExistingDirectory(self, str(tr("build.folder")), self.folder.text()):
            self.folder.setText(folder)
            self._edited()

    def _browse_ffmpeg(self):
        """Переносной ffmpeg для видео в игре (core/ffmpeg_bundle.py)."""
        path, _kind = QFileDialog.getOpenFileName(self, str(tr("build.ffmpeg")), self.ffmpeg.text())
        if path:
            self.ffmpeg.setText(path)
            self._edited()

    def _edited(self):
        (w, h), old = self.sizes.currentData(), self.profiles[self.active]
        self.profiles[self.active] = {**old, "folder": self.folder.text().strip() or old["folder"], "defines": ";".join(settings.defines(self.defines.text())), "scenes": self.scenes.chosen(),
                                      "target": settings.TARGETS[self.targets.checkedId()], "width": w, "height": h, "ffmpeg": self.ffmpeg.text().strip(), **{key: box.isChecked() for key, box in self.boxes.items()}}
        target = self.profiles[self.active]["target"]
        chosen = {"target": target, "graphics": self.graphics.order(), "auto_graphics": self.graphics.auto.isChecked()}
        self.profiles[self.active].update(chosen, graphics=settings.graphics_order(chosen))
        self.graphics.show_values(self.profiles[self.active])
        self.defines.setText(self.profiles[self.active]["defines"])
        self.show_state(False)
        self.changed.emit(self.profiles, self.active)

    def _choose(self, row):
        self.active = row
        self._show_profile()
        self.changed.emit(self.profiles, self.active)

    def _titles(self, but=-1):
        return [p["title"] for i, p in enumerate(self.profiles) if i != but]

    def _add(self):
        self._edited()                          # недописанное поле остаётся прежнему профилю
        self.profiles.append({**self.profiles[self.active], "title": settings.free_title(str(tr("build.profile_new")), self._titles())})
        self.active = len(self.profiles) - 1
        self._show_profiles()
        self.changed.emit(self.profiles, self.active)
        self.list.edit(self.active)

    def _remove(self):
        if len(self.profiles) > 1:
            del self.profiles[self.active]
            self.active = min(self.active, len(self.profiles) - 1)
            self._show_profiles()
            self.changed.emit(self.profiles, self.active)

    def _rename(self, row, title):
        if row < len(self.profiles):
            self.profiles[row] = {**self.profiles[row], "title": settings.free_title(title or self.profiles[row]["title"], self._titles(row))}
            self._show_profiles()
            self.changed.emit(self.profiles, self.active)

    # --- что происходит --------------------------------------------------------------------------
    def show_state(self, busy):
        ready = bool(self.values["scenes"]) and not busy
        self.only.setEnabled(ready)
        self.run.setEnabled(ready and self.values["target"] == settings.LINUX)
        self.stop.setVisible(busy)
        self.bar.setVisible(busy)
        self.list.setEnabled(not busy)
        self.open.setEnabled(not busy and settings.place(self.values).is_dir())

    def show_step(self, key, part):
        self.show_state(True)
        if key in ("scripts", "engine"):        # новая сборка; после конца итог остаётся виден
            self.shaders.hide()
        self.status.setText(str(tr(f"build.step_{key}")))
        self.bar.setValue(round(part * 1000))

    def show_shaders(self, counts):
        self.shaders.show_counts(counts)

    def show_end(self, text):
        self.show_state(False)
        self.status.setText(text)

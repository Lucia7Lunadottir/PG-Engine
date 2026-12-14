"""Окно Timeline: лента дорожек и «Свойства» выбранного клипа, ключа или дорожки. Правки сразу пишутся в файл и видны в сцене."""
import time as clock
from pathlib import Path
from types import SimpleNamespace

from PyQt6 import sip
from PyQt6.QtCore import QTimer, Qt, pyqtSignal
from PyQt6.QtGui import QKeySequence, QShortcut
from PyQt6.QtWidgets import QFormLayout, QHBoxLayout, QLabel, QScrollArea, QSplitter, QToolButton, QVBoxLayout, QWidget

from ...core import schema
from ...core.anim.timeline_model import TimelineModel, get, item_fields, track_fields
from ...kit import call, tr
from ...widgets.fields import EDITORS
from ...widgets.icons import set_icon
from ...widgets.number_box import FloatBox
from ...widgets.timeline_view import TimelineView
from .actions import TimelineActions
from .menus import TimelineMenus


class TimelinePanel(QWidget):
    opened = pyqtSignal()                       # открыли или закрыли файл: окно Timeline на C# покажет тот же
    preview = pyqtSignal(object, float)         # что показать в сцене (данные файла; None — вернуть сцену) и секунда
    tween_handles = pyqtSignal(object)          # конец клипа Tween — ручками в «Сцене»: (дорожка, клип) или None

    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.project = None
        self.path = None
        self.model = None
        self.time = 0.0
        self.playing = False
        self.last = 0.0
        self.chosen = (-1, -1)
        self.handles_on = None                  # клип Tween, чей конец сейчас правят ручками «Сцены»
        self.actions = TimelineActions(self)
        self.menus = TimelineMenus(self)
        self.timer = QTimer(self)
        self.timer.setInterval(16)
        self.timer.timeout.connect(self._tick)
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        column.addLayout(self._bar())
        split = QSplitter(Qt.Orientation.Horizontal)
        self.view = TimelineView()
        self.view.name_of = lambda item_id: self.doc.data["scene"].get(item_id, {}).get("name", "")
        self.form_host = QScrollArea()
        self.form_host.setWidgetResizable(True)
        split.addWidget(self.view)
        split.addWidget(self.form_host)
        split.setStretchFactor(0, 3)
        split.setStretchFactor(1, 1)
        column.addWidget(split, 1)
        self._connect()
        self._show_form()

    # --- из чего состоит -------------------------------------------------------------------------
    def _button(self, row, icon, key, slot):
        button = QToolButton()
        button.setObjectName("tool")
        set_icon(button, icon)
        call(button.setToolTip, tr(key))
        button.clicked.connect(lambda _=False: slot())
        row.addWidget(button)
        return button

    def _bar(self):
        row = QHBoxLayout()
        row.setContentsMargins(8, 4, 8, 4)
        row.setSpacing(6)
        self.title = QLabel()
        row.addWidget(self.title)
        self.play_button = self._button(row, "play", "timeline.play", self.toggle)
        self._button(row, "stop", "timeline.stop", self.stop)
        self.clock = FloatBox(0, 1e5)
        self.clock.setFixedWidth(80)
        self.clock.valueChanged.connect(self.scrub)
        row.addWidget(self.clock)
        self.add = QToolButton()
        self.add.setObjectName("tool")
        set_icon(self.add, "plus")
        call(self.add.setToolTip, tr("timeline.add_track"))
        self.add.setPopupMode(QToolButton.ToolButtonPopupMode.InstantPopup)
        self.add.setMenu(self.menus.tracks(self.add))
        row.addWidget(self.add)
        self.add_clip = QToolButton()               # новый клип на выбранной дорожке, там, где бегунок
        self.add_clip.setObjectName("tool")
        call(self.add_clip.setText, tr("timeline.add_clip"))
        call(self.add_clip.setToolTip, tr("timeline.add_clip_tip"))
        self.add_clip.clicked.connect(lambda _=False: self.actions.add_item(self.chosen[0], self.time))
        row.addWidget(self.add_clip)
        row.addStretch(1)
        return row

    def _connect(self):
        v = self.view
        v.scrubbed.connect(self.scrub)
        v.picked.connect(self._picked)
        v.add_wanted.connect(self.actions.add_item)
        v.remove_wanted.connect(self.actions.remove)
        v.track_flag.connect(self.actions.toggle_flag)
        v.menu_wanted.connect(self._menu)
        v.add_track_wanted.connect(lambda at: self.menus.tracks().exec(at))
        v.drag_started.connect(lambda: self.model and self.model.remember())
        v.placed.connect(lambda t, i, start, length: self.model.place(t, i, start, length) or self.changed(form=False))
        v.dropped.connect(lambda: (self.save(), self._show_form()))      # перенесли — Start и Length в «Свойствах» новые
        for keys, slot in (("Ctrl+Z", self.undo), ("Ctrl+Shift+Z", self.redo), ("Space", self.toggle),
                           ("S", lambda: self.actions.split_item(*self.chosen)), ("Ctrl+D", lambda: self.actions.duplicate_item(*self.chosen))):
            QShortcut(QKeySequence(keys), self, slot, context=Qt.ShortcutContext.WidgetWithChildrenShortcut)

    # --- файл ------------------------------------------------------------------------------------
    def open(self, path):
        self.stop()
        self.path = Path(path)
        self.model = TimelineModel.read(Path(path))
        self.chosen = (-1, -1)
        self.title.setText(self.path.stem)
        self.view.show_model(self.model)
        self._show_form()
        self._show()
        self.opened.emit()

    def close_file(self):
        self.stop()
        self.path = self.model = None
        if self.handles_on is not None:
            self.handles_on = None
            self.tween_handles.emit(None)
        self.title.setText("")
        self.view.show_model(TimelineModel())
        self.preview.emit(None, 0.0)

    def save(self):
        if self.model and self.path:
            self.model.write(self.path)

    def changed(self, form=True):
        self.view.show_model(self.model)
        if form:
            self._show_form()
        self._show()

    def undo(self):
        if self.model:
            self.model.undo()
            self.save()
            self.changed()

    def redo(self):
        if self.model:
            self.model.redo()
            self.save()
            self.changed()

    # --- время -----------------------------------------------------------------------------------
    def scrub(self, time):
        self.time = max(0.0, float(time))
        self._show()

    def toggle(self):
        if not self.model:
            return
        self.playing = not self.playing
        self.last = clock.monotonic()
        set_icon(self.play_button, "pause" if self.playing else "play")
        self.timer.start() if self.playing else self.timer.stop()

    def stop(self):
        self.playing = False
        self.timer.stop()
        set_icon(self.play_button, "play")
        self.scrub(0.0)

    def _tick(self):
        now = clock.monotonic()
        self.time += now - self.last
        self.last = now
        if self.model and self.time > self.model.length:
            self.time = 0.0
        self._show()

    def _show(self):
        self.view.show_time(self.time)
        self.clock.blockSignals(True)
        self.clock.setValue(round(self.time, 3))
        self.clock.blockSignals(False)
        if self.model:
            self.preview.emit(self.model.data, self.time)

    # --- правки ----------------------------------------------------------------------------------
    def add_track(self, kind):
        if not self.model:
            return
        chosen = self.doc.selection.get("scene") or [""]
        row = self.model.add_track(kind, chosen[0] if chosen[0] in self.doc.data["scene"] else "")
        self.save()
        self.chosen = (row, -1)
        self.changed()

    def _menu(self, row, item, time, at):
        """Правая кнопка по ленте: меню клипа, дорожки или пустого места."""
        if menu := self.menus.build(row, item, time):
            menu.exec(at)

    def _picked(self, track, item):
        if (track, item) != self.chosen and self.handles_on is not None:
            self.handles_on = None
            self.tween_handles.emit(None)        # другой клип — ручки конца прежнего убрать
        self.chosen = (track, item)
        self._show_form()

    # --- «Свойства» выбранного -------------------------------------------------------------------
    def _show_form(self):
        holder = QWidget()
        form = QFormLayout(holder)
        track, item = self.chosen
        if not self.model or not 0 <= track < len(self.model.tracks):
            form.addRow(QLabel(str(tr("timeline.hint" if self.model else "timeline.none"))))
            self.form_host.setWidget(holder)
            return
        data = self.model.tracks[track]
        spots = self.model.spots(data)
        target = data if item < 0 or item >= len(spots) else spots[item]
        fields = track_fields(data["type"]) if target is data else item_fields(data["type"])
        values = {f.name: get(target, f.name) if get(target, f.name) is not None else f.default for f in fields}
        context = SimpleNamespace(doc=self.doc, project=self.project, item_id=data.get("target", ""), command_items=lambda: [])
        for field in fields:
            if not schema.visible(field, values):
                continue
            editor = EDITORS[field.kind](field)
            editor.attach(context)
            editor.set_value(values[field.name])
            editor.edited.connect(lambda value, name=field.name, row=track, at=item if target is not data else -1, e=editor: self._edit(row, at, name, value, e))
            label = editor.label()
            if field.tip:                       # подсказка: ключ перевода (tip.…) или готовый текст
                label.setToolTip(str(tr(field.tip)) if field.tip.startswith("tip.") else field.tip)
            form.addRow(label, editor)
        if data["type"] == "Tween" and target is not data:
            form.addRow(self._end_button(track, item))
        self.form_host.setWidget(holder)

    def _end_button(self, track, item):
        """Конец клипа ручками в «Сцене» (W — место, E — поворот, R — размер), без объекта-цели."""
        button = QToolButton()
        button.setCheckable(True)
        button.setChecked(self.handles_on == (track, item))     # форма пересобирается (отмена, правка) — кнопка помнит
        call(button.setText, tr("timeline.tween_handles"))
        call(button.setToolTip, tr("timeline.tween_handles_tip"))
        button.toggled.connect(lambda on: self._handles(track, item, on))
        return button

    def _handles(self, track, item, on):
        self.handles_on = (track, item) if on else None
        self.tween_handles.emit(self.handles_on)

    def _edit(self, track, item, name, value, editor=None):
        if item < 0:
            self.model.set_track(track, name, value)
        else:
            self.model.set_item(track, item, name, value)
        self.save()
        self.changed(form=name in ("move", "turn", "resize"))
        if editor is not None and not sip.isdeleted(editor):
            # поле показывает, что записано: выбор анимации в окне поиска записывался в клип, а поле оставалось пустым,
            # и казалось, что значение сбросилось (её 12.12: «Timeline сбрасывает значение в Animation»)
            data = self.model.tracks[track]
            editor.set_value(get(data if item < 0 else self.model.spots(data)[item], name))

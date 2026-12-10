"""Окно «Анимация»: посмотреть любой клип на модели и сделать свой."""
import time as clock

from PyQt6.QtCore import QTimer, pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QHBoxLayout, QInputDialog, QLabel, QPushButton, QScrollArea, QSplitter, QStackedWidget, QToolButton, QVBoxLayout, QWidget

from ...core.anim import anim_clip as ac, anim_fields
from ...core.schema import Field
from ...core.anim.anim_editing import ClipEditing
from ...kit import call, tr
from ...widgets.curves import CurveView
from ...widgets.icons import set_icon
from ...widgets.number_box import FloatBox
from ...widgets.reference_fields import ClipEditor
from ...widgets.timeline import Timeline
from .targets import AnimTargets, row_title


class AnimationPanel(QWidget):
    preview = pyqtSignal(str, str, float)       # объект, клип («» — показать как в сцене), время
    info_wanted = pyqtSignal(str, str)          # клип, модель: спросить движок
    new_wanted = pyqtSignal()
    open_wanted = pyqtSignal(str)               # свой клип: прочитать файл в документ
    convert_wanted = pyqtSignal(str)            # .anim: перевести в свой клип, чтобы править

    def __init__(self, doc):
        super().__init__()
        self.doc, self.project, self.clip, self.item, self.time, self.length = doc, None, "", None, 0.0, 1.0
        self.joints, self.shapes, self.imported, self.target = [], [], [], None
        self.timer, self.last, self.edit = QTimer(self), 0.0, ClipEditing(doc)
        self.timer.setInterval(16)
        self.timer.timeout.connect(self._tick)
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        column.addLayout(self._bar())
        column.addWidget(self._body(), 1)
        doc.selected.connect(lambda s: s == "scene" and self._selected())
        doc.changed.connect(lambda s, ids: s == "clips" and self.clip in ids and self._clip_changed())
        doc.loaded.connect(self._selected)
        self.refresh()

    # --- из чего состоит ---------------------------------------------------------------
    def _button(self, row, name, key, slot):
        button = QToolButton()
        button.setObjectName("tool")
        set_icon(button, name)
        call(button.setToolTip, tr(key))
        button.clicked.connect(lambda _=False: slot())
        row.addWidget(button)
        return button

    def _bar(self):
        row = QHBoxLayout()
        row.setContentsMargins(8, 4, 8, 4)
        row.setSpacing(6)
        self.chooser = ClipEditor(Field("Clip", "clip", ""))            # окно с поиском, а не список
        self.chooser.attach(self)
        self.chooser.setFixedWidth(240)
        self.chooser.edited.connect(self.open)
        row.addWidget(self.chooser)
        self._button(row, "plus", "anim.new", self.new_wanted.emit)
        self.change = QPushButton()                     # у .anim: «Править» — перевести в свой клип
        call(self.change.setText, tr("anim.edit_unity"))
        call(self.change.setToolTip, tr("anim.edit_unity_tip"))
        self.change.clicked.connect(lambda _=False: self.convert_wanted.emit(self.clip))
        row.addWidget(self.change)
        self._button(row, "to_start", "anim.to_start", lambda: self.seek(0.0))
        self.play = self._button(row, "play", "anim.play", self.toggle)
        self.add = self._button(row, "key", "anim.key", self.add_key)
        self.flag = self._button(row, "flag", "anim.add_event", self._ask_event)
        self.curvy = QPushButton()
        self.curvy.setCheckable(True)
        call(self.curvy.setText, tr("anim.curves"))
        self.curvy.toggled.connect(lambda on: self.sheets.setCurrentIndex(1 if on else 0))
        row.addWidget(self.curvy)
        self.now, self.long, self.loop = FloatBox(0, 600), FloatBox(.05, 600), QCheckBox()
        self.now.valueChanged.connect(self.seek)
        self.long.valueChanged.connect(lambda v: self.edit.change({"length": v}))
        call(self.loop.setText, tr("anim.loop"))
        self.loop.clicked.connect(lambda on: self.edit.change({"loop": on}))
        for key, box in (("anim.time", self.now), ("anim.length", self.long)):
            label = QLabel()
            call(label.setText, tr(key))
            row.addWidget(label)
            box.setFixedWidth(70)
            row.addWidget(box)
        row.addWidget(self.loop)
        row.addStretch()
        return row

    def _body(self):
        self.targets, self.lane = AnimTargets(), Timeline()
        self.targets.picked.connect(self._pick)
        self.targets.edited.connect(self._edited)
        self.lane.scrubbed.connect(self.seek)
        self.lane.key_moved.connect(lambda row, old, new: (self.edit.move_key(row, old, new), self.seek(new)))
        self.lane.key_removed.connect(lambda row, time: self.edit.remove_key(row, time))
        self.lane.row_picked.connect(lambda row: self._pick(self.edit.target_of(row)))
        scroll = QScrollArea()
        scroll.setWidgetResizable(True)
        scroll.setWidget(self.lane)
        split = QSplitter()
        split.addWidget(self.targets)
        self.curves, self.sheets = CurveView(self.edit), QStackedWidget()
        self.curves.scrubbed.connect(self.seek)
        self.curves.edited.connect(self._show)
        self.sheets.addWidget(scroll)
        self.sheets.addWidget(self.curves)
        split.addWidget(self.sheets)
        split.setSizes([260, 700])
        split.setStretchFactor(1, 1)
        return split

    def _clip_changed(self):
        """Клип изменился — правкой или Ctrl+Z: окно и поза в «Сцене» — по нему (её 10.12: отмена «не работала», поза не менялась)."""
        self.refresh()
        self._show()

    # --- какой клип и чей --------------------------------------------------------------------
    @property
    def own(self):
        """Клип, который можно править, или None."""
        return self.edit.clip

    def _model(self):
        item = self.doc.data["scene"].get(self.item) or {"components": {}}
        return item["components"].get("MeshRenderer", {}).get("Model", "")

    def _selected(self):
        ids = [i for i in self.doc.selection["scene"] if not self.doc.data["scene"][i]["folder"]]
        new = ids[-1] if ids else None
        if new == self.item:
            return
        self.stop()
        if self.item and self.clip:
            self.preview.emit(self.item, "", 0.0)
        self.item, self.joints, self.shapes = new, [], []
        if self.isVisible():
            self._ask()
        self.refresh()

    def _ask(self):
        if self.item:
            self.info_wanted.emit(self.clip, self._model())

    def open(self, clip):
        self.stop()
        self.clip = self.edit.key = clip or ""
        self.time, self.imported = 0.0, []
        if self.clip.endswith(ac.SUFFIX):
            self.open_wanted.emit(self.clip)
        self._ask()
        self.refresh()
        self._show()

    def told(self, message):
        """Ответ движка о клипе."""
        self.joints = message["joints"]
        if message["name"] == self.clip and message["found"] and not self.own:
            self.imported, self.length = message["tracks"], message["length"]
        self.refresh()

    def showEvent(self, e):
        super().showEvent(e)
        self._ask()
        self.refresh()

    def hideEvent(self, e):
        self.stop()
        if self.item and self.clip:
            self.preview.emit(self.item, "", 0.0)       # ушли из окна — модель снова как в сцене
        super().hideEvent(e)

    # --- показать ----------------------------------------------------------------------------------
    def refresh(self):
        self.chooser.set_value(self.clip)
        own = self.own
        if own:
            self.length = own["length"]
        rows = [(row_title(t), [k[0] for k in t["keys"]]) for t in own["tracks"]] if own else [(name, []) for name in self.imported]
        self.change.setVisible(self.clip.lower().endswith(".anim"))
        self.lane.show_clip(rows, self.length)
        self.lane.show_time(self.time)
        for box, value in ((self.now, self.time), (self.long, self.length)):
            box.blockSignals(True)
            box.setValue(value)
            box.blockSignals(False)
        for widget in (self.add, self.flag, self.long, self.loop):
            widget.setEnabled(bool(own))
        self.loop.setChecked(own["loop"] if own else False)
        able = bool(self.own and self.item)
        unity = sorted({t["target"] for t in own["tracks"] if t["kind"] in ac.UNITY_BONES}) if able else ()
        self.targets.fill(self.joints if able else None, self.shapes, [name for name, _f in anim_fields.of(self.doc, self.project, self.item)] if able else (), unity,
                          anim_fields.children(self.doc, self.item) if able else ())
        self._show_value()
        self.curves.show_track(self.target, self.length)

    def _pick(self, target):
        self.target = tuple(target) if target else None
        self.curves.show_track(self.target, self.length)
        self._show_value()

    def _show_value(self):
        if not (self.own and self.target):
            key = "anim.no_object" if not self.item else "anim.no_clip" if not self.clip else ("anim.read_only_unity" if self.clip.lower().endswith(".anim") else "anim.read_only") if not self.own else "anim.choose"
            return self.targets.explain(key)
        if self.target[0] == "Event":
            return self.targets.explain("anim.event_hint")
        value = ac.sample(self.own, *self.target, self.time) if ac.find(self.own, *self.target) else self._current()
        if self.target[0] != "Field":
            return self.targets.show_value(self.target[0], value)
        field = next((f for name, f in anim_fields.of(self.doc, self.project, self.item) if name == self.target[1]), None)
        if field and value is not None:
            return self.targets.show_field(field, value)
        self.targets.explain("anim.no_field")

    def _current(self):
        """Значение, пока ключей нет: у объекта — как в сцене."""
        kind, target = self.target
        if kind == "Field" and self.item in self.doc.data["scene"]:
            item = self.doc.data["scene"][self.item]
            return anim_fields.to_key(anim_fields.value(self.doc, self.project, item, target), anim_fields.find(self.doc, self.project, item, target))
        if kind in ac.OBJECT and (own := anim_fields.child_id(self.doc, self.item, target)) in self.doc.data["scene"]:
            return list(self.doc.data["scene"][own]["components"]["Transform"][kind])        # у ребёнка — его место в сцене
        return ac.rest(kind)

    # --- время ------------------------------------------------------------------------------------------
    def _show(self):
        if self.item:
            self.preview.emit(self.item, self.clip, self.time)

    def seek(self, time):
        self.time = min(max(0.0, time), self.length)
        self.lane.show_time(self.time)
        self.curves.show_time(self.time)
        self.now.blockSignals(True)
        self.now.setValue(self.time)
        self.now.blockSignals(False)
        if not self.timer.isActive():
            self._show_value()
        self._show()

    def toggle(self):
        if self.timer.isActive():
            return self.stop()
        if self.clip and self.item:
            if self.time >= self.length:
                self.time = 0.0
            self.last = clock.monotonic()
            self.timer.start()
            set_icon(self.play, "pause")

    def stop(self):
        if self.timer.isActive():
            self.timer.stop()
            set_icon(self.play, "play")

    def _tick(self):
        now = clock.monotonic()
        time, self.last = self.time + now - self.last, now
        if time > self.length:
            if self.own and not self.own["loop"]:
                self.stop()
                return self.seek(self.length)
            time %= self.length
        self.seek(time)

    # --- правка --------------------------------------------------------------------------------------------
    def add_key(self):
        if self.own and self.item in self.doc.data["scene"]:
            if self.target and self.target[0] == "Field" and not ac.find(self.own, *self.target):
                self.edit.set_value(self.target, self.time, self._current())
            else:
                path = self.target[1] if self.target and self.target[0] in ac.OBJECT else ""          # ребёнок — его место, не родителя
                owner = anim_fields.child_id(self.doc, self.item, path) or self.item
                self.edit.add_key(self.target, self.time, self.doc.data["scene"][owner]["components"]["Transform"])

    def _ask_event(self):
        name, ok = QInputDialog.getText(self, tr("anim.add_event"), tr("anim.event_name"))
        if ok and name.strip():
            self.edit.set_value(("Event", name.strip()), self.time, 0.0)       # в этот момент движок позовёт OnAnimationEvent

    def _edited(self, value):
        self.edit.set_value(self.target, self.time, value)          # позу покажет _clip_changed

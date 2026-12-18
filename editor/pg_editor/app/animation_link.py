"""Связывает окно «Анимация» (оно на C#: engine/src/PG.Editor/Animation) с редактором: какой клип открыт и на ком,
где бегунок, что выбрано слева — и что окну показать (state). Правки клипа идут через документ (core/anim/anim_editing.py),
поэтому отменяются Ctrl+Z. Команды для окна — app/remote_animation.py; файлы клипов и движок — app/animation.py."""
from PyQt6.QtCore import QEvent, QObject, pyqtSignal

from ..core.anim import anim_clip, anim_fields
from ..core.anim.anim_editing import ClipEditing
from .animation_rows import AnimRows
from .window_place import WindowPlace


class AnimationLink(QObject):
    preview = pyqtSignal(str, str, float)       # объект, клип («» — показать как в сцене), время
    info_wanted = pyqtSignal(str, str)          # клип, модель: спросить движок
    new_wanted = pyqtSignal()
    open_wanted = pyqtSignal(str)               # свой клип: прочитать файл в документ
    convert_wanted = pyqtSignal(str)            # .anim: перевести в свой клип, чтобы править
    changed = pyqtSignal()                      # окну на C# — перечитать, что показывать

    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.project = None
        self.clip = ""
        self.item = None
        self.time = 0.0
        self.length = 1.0
        self.joints = []
        self.shapes = []
        self.imported = []
        self.target = None
        self.playing = False
        self.edit = ClipEditing(doc)
        self.rows = AnimRows(self)
        self.host = WindowPlace()               # место в окне редактора, куда встанет окно на C#
        self.host.installEventFilter(self)
        doc.selected.connect(lambda section: section == "scene" and self._selected())
        doc.changed.connect(lambda section, ids: section == "clips" and self.clip in ids and self._clip_changed())
        doc.loaded.connect(self._selected)

    def isVisible(self):
        """Видно ли окно «Анимация» (его вкладка открыта)."""
        return self.host.isVisible()

    def eventFilter(self, _watched, event):
        """Вкладку «Анимация» открыли — спросить движок о клипе; ушли с неё — модель снова как в сцене."""
        if event.type() == QEvent.Type.Show:
            self._ask()
            self.refresh()
        elif event.type() == QEvent.Type.Hide:
            self.stop()
            if self.item and self.clip:
                self.preview.emit(self.item, "", 0.0)
        return False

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
        ids = [entity_id for entity_id in self.doc.selection["scene"] if not self.doc.data["scene"][entity_id]["folder"]]
        new = ids[-1] if ids else None
        if new == self.item:
            return
        self.stop()
        if self.item and self.clip:
            self.preview.emit(self.item, "", 0.0)
        self.item = new
        self.joints = []
        self.shapes = []
        if self.isVisible():
            self._ask()
        self.refresh()

    def _ask(self):
        if self.item:
            self.info_wanted.emit(self.clip, self._model())

    def open(self, clip):
        self.stop()
        self.clip = self.edit.key = clip or ""
        self.time = 0.0
        self.imported = []
        if self.clip.endswith(anim_clip.SUFFIX):
            self.open_wanted.emit(self.clip)
        self._ask()
        self.refresh()
        self._show()

    def told(self, message):
        """Ответ движка о клипе."""
        self.joints = message["joints"]
        if message["name"] == self.clip and message["found"] and not self.own:
            self.imported = message["tracks"]
            self.length = message["length"]
        self.refresh()

    def refresh(self):
        """Что-то поменялось: окно перечитает state()."""
        if self.own:
            self.length = self.own["length"]
        self.changed.emit()

    def pick(self, target):
        """Выбрали строку слева или дорожку: (вид, цель) или None."""
        self.target = tuple(target) if target else None
        self.changed.emit()

    def state(self):
        """Всё, что показывает окно (app/animation_rows.py собирает строки, дерево и поле значения)."""
        return self.rows.state()

    def current(self):
        """Значение, пока ключей нет: у объекта — как в сцене."""
        kind, target = self.target
        if kind == "Field" and self.item in self.doc.data["scene"]:
            item = self.doc.data["scene"][self.item]
            return anim_fields.to_key(anim_fields.value(self.doc, self.project, item, target), anim_fields.find(self.doc, self.project, item, target))
        if kind in anim_clip.OBJECT and (own := anim_fields.child_id(self.doc, self.item, target)) in self.doc.data["scene"]:
            return list(self.doc.data["scene"][own]["components"]["Transform"][kind])        # у ребёнка — его место в сцене
        return anim_clip.rest(kind)

    # --- время ------------------------------------------------------------------------------------------
    def _show(self):
        if self.item:
            self.preview.emit(self.item, self.clip, self.time)

    def seek(self, time):
        """Поставить бегунок: поза в «Сцене» — в этот момент."""
        self.time = min(max(0.0, time), self.length)
        self._show()
        if not self.playing:                    # пока играет, окно само двигает бегунок: перечитывать всё на каждый такт незачем
            self.changed.emit()

    def play(self, on):
        """Играть или пауза. Тактами двигает время само окно (команда anim_seek); здесь — можно ли играть."""
        if not on:
            return self.stop()
        if self.clip and self.item:
            if self.time >= self.length:
                self.time = 0.0
            self.playing = True
            self.changed.emit()

    def toggle(self):
        self.play(not self.playing)

    def stop(self):
        if self.playing:
            self.playing = False
            self.changed.emit()

    # --- правка --------------------------------------------------------------------------------------------
    def add_key(self):
        """Кнопка «ключ»: запомнить выбранное (или то, как объект стоит в сцене) в этот момент времени."""
        if not (self.own and self.item in self.doc.data["scene"]):
            return
        if self.target and self.target[0] == "Field" and not anim_clip.find(self.own, *self.target):
            return self.edit.set_value(self.target, self.time, self.current())
        path = self.target[1] if self.target and self.target[0] in anim_clip.OBJECT else ""          # ребёнок — его место, не родителя
        owner = anim_fields.child_id(self.doc, self.item, path) or self.item
        self.edit.add_key(self.target, self.time, self.doc.data["scene"][owner]["components"]["Transform"])

    def add_event(self, name):
        """Событие клипа: в этот момент движок позовёт OnAnimationEvent."""
        if name.strip():
            self.edit.set_value(("Event", name.strip()), self.time, 0.0)

    def set_value(self, value):
        """В поле значения поправили число: ключ выбранной дорожки в этот момент (позу покажет _clip_changed)."""
        if not (self.own and self.target):
            return
        if self.target[0] == "Field":
            field = self.rows.field()
            value = anim_fields.to_key(value, field) if field else None
        if value is not None:
            self.edit.set_value(self.target, self.time, value)

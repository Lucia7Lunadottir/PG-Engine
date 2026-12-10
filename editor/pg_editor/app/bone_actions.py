"""Кости в «Сцене» и «Иерархии», как в Unity (её 10.12: «как в Unity: кость в сцене»).

Выделили модель — движок присылает её скелет в позе клипа окна «Анимация» (scene/skeleton.py рисует его, «Иерархия» —
ветку «Скелет»). Выбрали кость щелчком в «Сцене» или в «Иерархии» — окно «Анимация» показывает её поворот. Тянут гизмо
«Вращать» или «Двигать» — движок считает, какой поворот (Turn) или сдвиг (Place) кости записать, и ключ встаёт в открытый
клип в текущий момент, как запись в Unity. Своего клипа нет — откроется .pganim из Idle или новый."""
from PyQt6.QtCore import QObject, QTimer

from ..core import anim_clip as ac
from ..scene.skeleton import Skeleton


class BoneActions(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window, self.doc, self.panel, self.engine = window, window.doc, window.animation, window.engine
        self.skeleton, self.start, self.ready, self.tries = Skeleton(), {}, False, 0
        self.retry = QTimer(self)               # свой таймер: закрыли окно — он уходит вместе с ним
        self.retry.setSingleShot(True)
        self.retry.setInterval(400)
        self.retry.timeout.connect(self._posed)
        window.viewport.context.skeleton = self.skeleton
        self.skeleton.wanted = lambda: self.panel.isVisible() or bool(self.skeleton.bone)       # в обычной работе со сценой не мешают
        self.skeleton.changed.connect(self._changed)
        self.skeleton.began.connect(self._began)
        self.skeleton.dragged.connect(self._dragged)
        # методы, а не лямбды: закрыли окно — Qt снимет подписки вместе с этим объектом
        window.hierarchy.bone_chosen.connect(self._chosen)
        self.doc.selected.connect(self._selected)
        self.doc.changed.connect(self._scene_changed)
        self.panel.preview.connect(self._posed)
        if self.engine:
            self.engine.skeleton.connect(self._shown)
            self.engine.ready.connect(self._posed)
            self.engine.bone_key.connect(self._keyed)

    def _chosen(self, name):
        self.skeleton.choose(name or None)

    def _selected(self, section):
        if section == "scene":
            self._follow()

    def _scene_changed(self, section, ids):
        """Модель поставили или сменили у выделенного, объект сдвинули — кости в другом месте."""
        if section == "scene" and set(ids or ()) & set(self.doc.selection["scene"]):
            self._follow()

    def _posed(self, *_):
        """Поза сменилась (время, клип, ключ) или движок запустился."""
        self.ask()

    def _model(self):
        """Выделенный объект с моделью (последний) или None."""
        chosen = [i for i in self.doc.selection["scene"] if i in self.doc.data["scene"]]
        item = self.doc.data["scene"][chosen[-1]] if chosen else None
        return chosen[-1] if item and item["components"].get("MeshRenderer", {}).get("Model") else None

    def _follow(self):
        self.tries = 0
        self.skeleton.follow(self._model())
        self.ask()

    def _clip(self):
        """Клип, в позе которого показывать кости: тот, что в окне «Анимация» показан на этом объекте."""
        return self.panel.clip if self.panel.item == self.skeleton.entity and self.panel.isVisible() else ""

    def ask(self):
        if self.engine and self.skeleton.entity:
            self.engine.send(type="skeleton", id=self.skeleton.entity, clip=self._clip(), time=self.panel.time)
            self._again()

    def _again(self):
        """Модель только что поставили — движок ещё грузит её (или сам ещё запускается): спросить ещё раз чуть позже."""
        if not self.skeleton.bones and self.tries < 20:
            self.tries += 1
            self.retry.start()          # спросит снова; кости придут — _again больше не позовут

    def _shown(self, message):
        self.skeleton.show(message)
        if self.skeleton.bones:
            self.tries = 0

    def _changed(self):
        self.window.viewport.update()
        self.window.hierarchy.show_bones(self.skeleton.entity, self.skeleton.bones, self.skeleton.bone)
        if self.skeleton.bone and self.panel.target != ("Turn", self.skeleton.bone):
            self.panel.target = ("Turn", self.skeleton.bone)       # окно «Анимация» показывает поворот выбранной кости
            self.panel.refresh()

    # --- гизмо -> ключ ----------------------------------------------------------------------------
    def _began(self, kind):
        """Начали тянуть: нужен свой клип; запомнить значение дорожки в этот момент — от него и считать."""
        item = self.doc.data["scene"].get(self.skeleton.entity)
        clip = self.window.clips.own_clip(item, bones=True) if item else None
        self.ready = bool(clip) and self.panel.item == self.skeleton.entity
        if self.ready:
            self.start = {kind: ac.sample(clip, kind, self.skeleton.bone, self.panel.time) if ac.find(clip, kind, self.skeleton.bone) else ac.rest(kind)}

    def _dragged(self, kind, change, gesture):
        if self.ready and self.engine and kind in self.start:
            self.engine.flush()
            self.engine.send(type="bone_turn" if kind == "Turn" else "bone_move", id=self.skeleton.entity, clip=self.panel.clip,
                             time=self.panel.time, bone=self.skeleton.bone, start=self.start[kind], gesture=gesture, **change)

    def _keyed(self, message):
        """Ответ движка: какой ключ записать. Жест тот же — одна отмена на всё перетаскивание."""
        if self.ready and message.get("id") == self.skeleton.entity and self.panel.own:
            target = (message["kind"], message["bone"])
            self.panel.edit.set_value(target, self.panel.time, [round(v, 4) for v in message["value"]])
            self.panel.target = target
            self.panel.refresh()
            self.panel.seek(self.panel.time)            # показать новую позу

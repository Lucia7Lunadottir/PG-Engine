"""Кости в «Сцене» и «Иерархии», как в Unity (её 10.12: «как в Unity: кость в сцене»).

Выделили модель — движок присылает её скелет в позе клипа окна «Анимация» (scene/skeleton.py рисует его, «Иерархия» —
ветку «Скелет»). Выбрали кость щелчком в «Сцене» или в «Иерархии» — окно «Анимация» показывает её поворот. Тянут гизмо
«Вращать» или «Двигать» — движок считает, какой поворот (Turn) или сдвиг (Place) кости записать, и ключ встаёт в открытый
клип в текущий момент, как запись в Unity. С галочкой Auto IK у «Двигать» кость тянется к мыши, а поворачиваются её
родители (Turn каждого, движок — Rig.Reach), как Auto IK в Blender. Своего клипа нет — откроется .pganim из Idle или новый."""
from PyQt6.QtCore import QObject, QTimer

from ..core.anim import anim_clip
from ..core import transforms
from ..scene.skeleton import Skeleton


class BoneActions(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.doc = window.doc
        self.panel = window.animation
        self.engine = window.engine
        self.skeleton = Skeleton()
        self.start = {}
        self.ready = False
        self.tries = 0
        # перетаскивание кости: следующая просьба и ждём ли ответа
        self.waiting = None
        self.asking = False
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
            self.engine.bone_keys.connect(self._chain_keyed)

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
        chosen = [entity_id for entity_id in self.doc.selection["scene"] if entity_id in self.doc.data["scene"]]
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
            self.engine.flush()                     # сначала правки клипа: кости — в его новой позе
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
        if self.ready and kind == "Reach":                  # Auto IK: тянем саму кость — от того места, где она была
            at = self.skeleton.at(self.skeleton.bone)
            self.start = {kind: [at.x(), at.y(), at.z()]}
        elif self.ready:
            self.start = {kind: anim_clip.sample(clip, kind, self.skeleton.bone, self.panel.time) if anim_clip.find(clip, kind, self.skeleton.bone) else anim_clip.rest(kind)}

    def _dragged(self, kind, change, gesture):
        """Мышь двигается чаще, чем движок отвечает: в пути одна просьба, а пока ждём — только самая свежая (без лагов)."""
        if self.ready and self.engine and kind in self.start:
            self.waiting = (kind, change, gesture)
            if not self.asking:
                self._send()

    def _send(self):
        if self.waiting is None:
            self.asking = False
            return
        (kind, change, gesture), self.waiting, self.asking = self.waiting, None, True
        self.engine.flush()
        common = {"id": self.skeleton.entity, "clip": self.panel.clip, "time": self.panel.time, "bone": self.skeleton.bone, "gesture": gesture}
        if kind == "Reach":
            target = [start_value + shift for start_value, shift in zip(self.start[kind], change["shift"])]
            move = self.window.viewport.tools["move"].values
            return self.engine.send(type="bone_reach", target=target, chain=move.get("Chain", 2), **self._hint(move.get("Hint")), **common)
        self.engine.send(type="bone_turn" if kind == "Turn" else "bone_move", start=self.start[kind], **change, **common)

    def _hint(self, hint):
        """Где объект Hint в мире; нет его — без hint."""
        scene = self.window.doc.data["scene"]
        if not hint or hint not in scene:
            return {}
        at = transforms.origin(scene, hint)
        return {"hint": [at.x(), at.y(), at.z()]}

    def _keyed(self, message):
        """Ответ движка: какой ключ записать (позу покажет окно «Анимация» само). Жест тот же — одна отмена на перетаскивание."""
        if self.ready and message.get("id") == self.skeleton.entity and self.panel.own:
            target = (message["kind"], message["bone"])
            self.panel.target = target
            self.panel.edit.set_value(target, self.panel.time, [round(number, 4) for number in message["value"]], ("bone", message.get("gesture", "")))
        self._send()                                    # ответ пришёл — можно следующую

    def _chain_keyed(self, message):
        """Auto IK: повороты всей цепочки — одной правкой."""
        if self.ready and message.get("id") == self.skeleton.entity and self.panel.own:
            values = [(("Turn", bone_key["bone"]), [round(number, 4) for number in bone_key["value"]]) for bone_key in message.get("keys", [])]
            self.panel.edit.set_values(values, self.panel.time, ("bone", message.get("gesture", "")))
        self._send()

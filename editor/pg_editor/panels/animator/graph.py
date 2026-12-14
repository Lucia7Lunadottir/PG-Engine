"""Холст «Аниматора»: состояния-плашки и стрелки между ними."""
from PyQt6.QtCore import QPointF, QRectF, Qt, pyqtSignal
from PyQt6.QtWidgets import QMenu

from ...core.anim import controller as ctl, controller_groups as groups
from ...kit import tr
from .items import FIXED, HEIGHT, WIDTH, ArrowItem, StateItem
from ..shared.canvas import CanvasView

MIN_SCALE = .6                          # мельче надписи не видно
GAP = 60


class AnimatorGraph(CanvasView):
    """Граф слоя контроллера (как окно Animator в Unity). Сам правок не пишет: новый слой отдаёт сигналом edited,
    окно «Аниматор» кладёт его в контроллер. group — какая группа открыта ("" — слой целиком)."""
    picked = pyqtSignal(str, list)          # "state", "group", "transition" или "" и их id
    edited = pyqtSignal(object)             # новый слой
    entered = pyqtSignal()                  # открыли другую группу

    def __init__(self):
        super().__init__()
        self.layer = None
        self.states = {}
        self.arrows = {}
        self.busy = False
        self.wire = None
        self.group = ""
        self.setSceneRect(-8000, -8000, 16000, 16000)
        self.setMouseTracking(True)
        self.scene().selectionChanged.connect(self._selected)

    # --- данные -> холст --------------------------------------------------------------
    def show_layer(self, layer):
        """Показать слой: состояния и группы открытой группы, стрелки между ними. Старые плашки переиспользуются."""
        self.busy = True
        self.layer = layer
        if not layer or self.group not in layer["groups"]:
            self.group = ""
        inside = {k: v for kind in ("states", "groups") for k, v in layer[kind].items() if groups.home(layer, k) == self.group} if layer else {}
        fixed = [k for k in FIXED if layer and (self.group or k != groups.UP)]
        for key in [k for k in self.states if k not in inside and k not in fixed]:
            self.scene().removeItem(self.states.pop(key))
        first = (layer["groups"][self.group]["default"] if self.group else layer["default"]) if layer else ""
        for key, data in inside.items():
            self._item(key).show(data, key == first or (bool(first) and groups.shown(layer, first, self.group) == key), key in layer["groups"])
            self.states[key].setPos(data["x"], data["y"])
        self._fixed(fixed, inside)
        self._arrows(layer["transitions"] if layer else ())
        self.busy = False
        self.place_arrows()

    def _item(self, key):
        """Плашка состояния или группы по ключу: есть — та же, нет — новая на поле."""
        if key not in self.states:
            self.states[key] = StateItem(self, key)
            self.scene().addItem(self.states[key])
        return self.states[key]

    def _fixed(self, keys, inside):
        """Entry, Any State и Exit — по краям, чтобы не накрыть состояния."""
        left = min((d["x"] for d in inside.values()), default=0) - WIDTH - GAP
        right = max((d["x"] for d in inside.values()), default=0) + WIDTH + GAP
        top = min((d["y"] for d in inside.values()), default=0)
        for n, key in enumerate(keys):
            new = key not in self.states
            outside = groups.home(self.layer, self.group)
            name = f"↑ {self.layer['groups'][outside]['name'] if outside else self.layer['name']}" if key == groups.UP else FIXED[key][0]
            self._item(key).show({"name": name}, False, False)
            if new:
                self.states[key].setPos(right if key == groups.EXIT else left, top + n * (HEIGHT + 18))

    def enter(self, key):
        """Открыть группу; UP — выйти наружу, "" — сам слой."""
        if not self.layer:
            return
        self.group = groups.home(self.layer, self.group) if key == groups.UP else key
        for item in self.states.values():
            self.scene().removeItem(item)
        for arrow in self.arrows.values():
            self.scene().removeItem(arrow)
        self.states = {}
        self.arrows = {}
        self.show_layer(self.layer)
        self.fit()
        self.entered.emit()

    def _arrows(self, transitions):
        """Стрелки слоя: несколько переходов между одной парой — одна стрелка (у неё список ids)."""
        found = {}
        for t in transitions:
            if (pair := groups.ends(self.layer, t, self.group)) and pair[0] in self.states and pair[1] in self.states:
                found.setdefault(pair, []).append(t["id"])
        for pair in [e for e in self.arrows if e not in found]:
            self.scene().removeItem(self.arrows.pop(pair))
        for pair, ids in found.items():
            if pair not in self.arrows:
                self.arrows[pair] = ArrowItem(self, *pair)
                self.scene().addItem(self.arrows[pair])
            self.arrows[pair].ids = ids

    def place_arrows(self):
        """Плашку сдвинули — перерисовать стрелки."""
        if not self.busy:
            for arrow in self.arrows.values():
                arrow.place()
            self.viewport().update()

    def fit(self):
        """Показать всё."""
        box = QRectF()
        for item in self.states.values():
            box = box.united(item.sceneBoundingRect())
        if not box.isEmpty():
            self.fitInView(box.adjusted(-60, -60, 60, 60), Qt.AspectRatioMode.KeepAspectRatio)
            scale = self.transform().m11()
            if not MIN_SCALE <= scale <= 1:     # мельче не прочитать: лучше показать начало крупно
                self.resetTransform()
                self.scale(*[min(1, max(MIN_SCALE, scale))] * 2)
                first = self.states.get(self.layer["default"]) if self.layer else None
                self.centerOn(first.middle() if first and scale < MIN_SCALE else box.center())

    def show_live(self, order, state, next_state, progress):
        """Что сейчас играет. order — id состояний по порядку, как их нумерует движок."""
        def key(n):
            i = order[n] if 0 <= n < len(order) else None
            return groups.shown(self.layer, i, self.group) if i and self.layer and i in self.layer["states"] else None
        now = key(state)
        then = key(next_state)
        for name, item in self.states.items():
            item.live = progress if name == now and then in (None, now) else 1 - progress if name == now else progress if name == then else None
            item.update()
        for ends, arrow in self.arrows.items():
            arrow.live = then is not None and ends[1] == then and ends[0] in (now, ctl.ANY)
        self.viewport().update()

    # --- действия человека -------------------------------------------------------------------
    def _selected(self):
        """Выделение на поле → сигнал picked: что показать в «Свойствах» (состояние, группа или переход)."""
        items = self.scene().selectedItems()
        if not items:
            return self.picked.emit("", [])
        one = items[-1]
        if isinstance(one, ArrowItem):
            return self.picked.emit("transition", list(one.ids))
        self.picked.emit("group" if one.group else "state", [one.key] if one.key not in FIXED else [])

    def chosen(self):
        """Выделенные состояния и группы."""
        return [i.key for i in self.scene().selectedItems() if isinstance(i, StateItem) and i.key not in FIXED]

    def commit_positions(self):
        """Плашки перетащили — записать их новые места в слой (одной правкой)."""
        layer = self.layer
        for key, item in self.states.items():
            data = layer["states"].get(key) or layer["groups"].get(key)
            if data and (data["x"], data["y"]) != (item.x(), item.y()):
                layer = groups.move(layer, key, x=item.x(), y=item.y())
        if layer is not self.layer:
            self.edited.emit(layer)

    def add_state(self, at, clip=""):
        """Новое состояние в точке at; если бросили клип — с ним и его именем."""
        name = clip.rsplit("/", 1)[-1].rsplit("#", 1)[-1].rsplit(".", 1)[0] if clip else str(tr("animator.state"))
        self.edited.emit(ctl.add_state(self.layer, {**ctl.state(name, at.x(), at.y(), clip), "group": self.group})[0])

    def add_group(self, at):
        """Новая группа состояний (State Machine внутри слоя) в точке at."""
        self.edited.emit(groups.add(self.layer, groups.group(str(tr("animator.group")), at.x(), at.y(), self.group))[0])

    def gather(self):
        """Выделенное — в новую группу."""
        if keys := self.chosen():
            self.edited.emit(groups.gather(self.layer, keys, self.group, str(tr("animator.group")))[0])

    def remove_selected(self):
        """Delete: убрать выделенные переходы, состояния и группы."""
        layer = self.layer
        for item in self.scene().selectedItems():
            if isinstance(item, ArrowItem):
                for i in item.ids:
                    layer = ctl.remove_transition(layer, i)
            elif item.key in layer["groups"]:
                layer = groups.remove(layer, item.key)
            elif item.key in layer["states"]:
                layer = ctl.remove_state(layer, item.key)
        self.edited.emit(layer)

    def keyPressEvent(self, e):
        """Delete — убрать выделенное, F — показать всё."""
        if e.key() in (Qt.Key.Key_Delete, Qt.Key.Key_Backspace) and self.layer:
            self.remove_selected()
        elif e.key() == Qt.Key.Key_F:
            self.fit()
        else:
            super().keyPressEvent(e)

    def event(self, e):
        """Delete и F здесь — графу, а не меню редактора."""
        if e.type() == e.Type.ShortcutOverride and e.key() in (Qt.Key.Key_Delete, Qt.Key.Key_F):
            e.accept()
            return True
        return super().event(e)

    def state_at(self, pos):
        """Плашка состояния под точкой окна или None."""
        return next((i for i in self.items(pos) if isinstance(i, StateItem)), None)

    def contextMenuEvent(self, e):
        """Правая кнопка: по пустому месту — новое состояние или группа; по плашке — переход, «по умолчанию», у группы —
        открыть или распустить; у выделенного — собрать в группу и удалить."""
        if not self.layer:
            return
        menu = QMenu(self)
        item = self.state_at(e.pos())
        at = self.mapToScene(e.pos())
        if item is None:
            menu.addAction(str(tr("animator.new_state")), lambda: self.add_state(at))
            menu.addAction(str(tr("animator.new_group")), lambda: self.add_group(at))
        elif item.key not in (groups.EXIT, groups.UP):
            menu.addAction(str(tr("animator.new_transition")), lambda: self.start_wire(item))
        if item is not None and item.key not in FIXED:
            menu.addAction(str(tr("animator.make_default")), lambda: self.edited.emit(groups.set_default(self.layer, self.group, item.key)))
        if item is not None and item.group:
            menu.addAction(str(tr("animator.open_group")), lambda: self.enter(item.key))
            menu.addAction(str(tr("animator.dissolve")), lambda: self.edited.emit(groups.dissolve(self.layer, item.key)))
        if self.chosen():
            menu.addAction(str(tr("animator.gather")), self.gather)
        if self.chosen() or any(isinstance(i, ArrowItem) for i in self.scene().selectedItems()):
            menu.addAction(str(tr("edit.delete")), self.remove_selected)
        menu.exec(e.globalPos())

    def start_wire(self, item):
        """Тянем стрелку: следующий щелчок по состоянию её закончит."""
        self.wire = item.key
        self.viewport().setCursor(Qt.CursorShape.CrossCursor)

    def mousePressEvent(self, e):
        """Если тянем новый переход — щелчок по плашке его заканчивает (connect_to); иначе обычное выделение."""
        if self.wire is not None:
            start, self.wire = self.wire, None
            self.viewport().unsetCursor()
            end = self.state_at(e.position().toPoint())
            if end is not None:
                self.connect_to(start, end.key, e.globalPosition().toPoint())
            return
        super().mousePressEvent(e)

    def connect_to(self, start, end, at=None):
        """Стрелка между двумя плашками. Ведём наружу — спросить, куда именно."""
        if end == groups.UP:
            return self._ask_outside(start, at)
        if end == groups.ENTRY:
            return None
        begin = groups.ENTRY + self.group if start == groups.ENTRY else start
        if end != start and groups.known(self.layer, {"from": begin, "to": end}):
            self.edited.emit(ctl.connect(self.layer, begin, end)[0])

    def _ask_outside(self, start, at):
        """Переход в состояние снаружи открытой группы: меню со списком таких состояний."""
        menu = QMenu(self)
        layer = self.layer
        for key in [k for k in (*layer["states"], *layer["groups"]) if groups.shown(layer, k, self.group) == groups.UP and k not in groups.chain(layer, self.group)]:
            path = [layer["groups"][g]["name"] for g in groups.chain(layer, groups.home(layer, key))[1:]]
            name = (layer["states"].get(key) or layer["groups"][key])["name"]
            menu.addAction(" / ".join([*path, name]), lambda k=key: self.connect_to(start, k))
        if not menu.isEmpty():
            menu.exec(at)

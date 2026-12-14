"""Что лежит на холсте графа: ноды и провода."""
from PyQt6.QtCore import QPointF, QRectF, Qt
from PyQt6.QtGui import QColor, QPainterPath, QPainterPathStroker, QPen
from PyQt6.QtWidgets import QGraphicsItem, QGraphicsPathItem

from ...core import schema
from ...core.logic import interfaces as logic_interfaces
from ...core.logic import ports as logic_ports
from ...kit import qt, tr
from .node_search import meaning

COLORS = {"any": "#b7bdf8", "wire": "#b7bdf8", "float": "#8bd5ca", "vec2": "#a6da95", "vec3": "#eed49f", "vec4": "#f5a97f",
          "texture": "#c6a0f6", "particles": "#ed8796",
          # «Логика»: белый провод — порядок действий, как в Unreal; остальные — значения
          "flow": "#f4f4f4", "bool": "#ed8796", "vector3": "#eed49f", "color": "#f5bde6", "string": "#f0c6c6", "object": "#7dc4e4", "array": "#8aadf4"}
ASSET = "#a6da95"           # ассеты (Timeline, Scene, AudioClip…): кружки одного цвета
WIDTH = 190
HEAD = 34
ROW = 26
RADIUS = 6
PICTURE = 120
# поток частиц VFX идёт сверху вниз, как стопка блоков: вход — кружок над узлом, выход — под ним (её 14.12)
DOWN = ("particles",)


def curve(a, b, down=False):
    """Провод: плавная кривая от выхода a ко входу b (изгиб тем сильнее, чем дальше узлы). down — сверху вниз."""
    path = QPainterPath(a)
    if down:
        bend = max(40.0, abs(b.y() - a.y()) / 2)
        path.cubicTo(a + QPointF(0, bend), b - QPointF(0, bend), b)
        return path
    bend = max(40.0, abs(b.x() - a.x()) / 2)
    path.cubicTo(a + QPointF(bend, 0), b - QPointF(bend, 0), b)
    return path


def rows(*sides):
    """Сколько строк с кружками сбоку: поток частиц сверху и снизу строк не занимает."""
    return sum(1 for side in sides for kind in side.values() if kind not in DOWN)


class NodeItem(QGraphicsItem):
    """Узел графа на поле: заголовок, кружки входов слева и выходов справа, поля значений. QGraphicsItem —
    «нарисуй сам» элемент поля (paint, boundingRect), как VisualElement с generateVisualContent."""
    def __init__(self, view, item_id, data):
        super().__init__()
        self.view = view
        self.item_id = item_id
        self.kind = data["type"]
        self.type = schema.GRAPHS[view.section][self.kind]
        self.setToolTip(meaning(self.kind))
        self.inputs, self.outputs = logic_ports.ports(view.section, data, view.doc.data[view.section])
        self.plain = HEAD + ROW * max(1, rows(self.inputs, self.outputs)) + 10      # высота без превью
        self.height = self.plain
        self.picture = None
        self.title = self.kind
        self.notes = []             # строки внутри узла без кружков: методы, которые обещает Implements
        self.glow = 0.0             # «сработал» во время игры: 1 — только что, гаснет (panels/graph/flash.py)
        self.problem = ""           # ошибка сборки C# на этом узле (app/logic_problems.py)
        # точка остановки и значения входов при остановке (app/logic_debugger.py)
        self.breakpoint = False
        self.values = {}
        flags = QGraphicsItem.GraphicsItemFlag
        self.setFlags(flags.ItemIsMovable | flags.ItemIsSelectable | flags.ItemSendsGeometryChanges)

    def load(self, data):
        """Показать запись узла: место, кружки (у «Логики» их число зависит от других узлов), подсказки Implements."""
        self.setPos(data["x"], data["y"])
        items = self.view.doc.data[self.view.section]
        ports = logic_ports.ports(self.view.section, data, items)
        notes = logic_interfaces.promised(items, data) if self.kind == "Implements" else []
        if (ports, notes) != ((self.inputs, self.outputs), self.notes):     # больше параметров или методов — выше узел
            self.prepareGeometryChange()
            (self.inputs, self.outputs), self.notes = ports, notes
            plain = HEAD + ROW * max(1, rows(self.inputs, self.outputs) + len(self.notes)) + 10
            self.height += plain - self.plain
            self.plain = plain
        values = data.get("values", {})
        name = values.get("Name", "") or (values.get("Interface", "") if self.kind == "Implements" else "")
        # у узла с именем (переменная «Логики», поле Shader Graph, интерфейс у Implements) — его имя: так их отличить (её 10.12)
        self.title = f"{name}  ·  {self.kind}" if isinstance(name, str) and name else self.kind
        self.update()

    def show_picture(self, image):
        """Превью под кружками; None — убрать."""
        height = self.plain + (PICTURE + 10 if image else 0)
        if height != self.height:
            self.prepareGeometryChange()
            self.height = height
            self.view.refresh_links(self.item_id)            # кружок потока под узлом сдвинулся вниз
        self.picture = image
        self.update()

    def boundingRect(self):
        """Прямоугольник, внутри которого узел рисует себя (Qt спрашивает, что перерисовывать). С запасом на кружки."""
        return QRectF(-RADIUS - 2, -RADIUS - 2, WIDTH + 2 * RADIUS + 4, self.height + 2 * RADIUS + 4)

    def ports(self):
        """(имя, тип, это_вход, точка) для каждого порта. Поток частиц — над узлом и под ним, остальное — по бокам."""
        y = HEAD + ROW / 2 + 4
        for name, kind in self.outputs.items():
            if kind in DOWN:
                yield name, kind, False, QPointF(WIDTH / 2, self.height)
                continue
            yield name, kind, False, QPointF(WIDTH, y)
            y += ROW
        for name, kind in self.inputs.items():
            if kind in DOWN:
                yield name, kind, True, QPointF(WIDTH / 2, 0)
                continue
            yield name, kind, True, QPointF(0, y)
            y += ROW

    def port_at(self, pos):
        """Кружок под точкой pos (в координатах узла) или None."""
        return next((p for p in self.ports() if (p[3] - pos).manhattanLength() < 16), None)

    def port_point(self, name, is_input):
        """Где кружок name на поле (для концов проводов)."""
        return next(self.mapToScene(p[3]) for p in self.ports() if p[0] == name and p[2] == is_input)

    def show_break(self, on):
        """Показать или убрать точку остановки (F9, «Логика»)."""
        self.breakpoint = on
        self.update()

    def show_values(self, values):
        """Остановились на узле: что пришло во входы — подписью у кружков."""
        self.values = dict(values)
        self.update()

    def show_problem(self, text):
        """Ошибка сборки на узле: красная рамка и текст в подсказке; пусто — убрать."""
        self.problem = text
        self.setToolTip(f"⚠ {text}\n\n{meaning(self.kind)}" if text else meaning(self.kind))
        self.update()

    def paint(self, p, _option, _widget=None):
        """Нарисовать узел: рамка ошибки, свечение «здесь игра», тело, заголовок, кружки и подписи."""
        body = QRectF(0, 0, WIDTH, self.height)
        if self.problem:
            p.setPen(QPen(qt.theme_color("red"), 4))
            p.setBrush(Qt.BrushStyle.NoBrush)
            p.drawRoundedRect(body.adjusted(-4, -4, 4, 4), 13, 13)
        if self.glow > 0:
            p.setPen(QPen(qt.theme_color("yellow", int(255 * self.glow)), 6))
            p.setBrush(Qt.BrushStyle.NoBrush)
            p.drawRoundedRect(body.adjusted(-3, -3, 3, 3), 12, 12)
        p.setPen(QPen(qt.theme_color("accent" if self.isSelected() else "surface2"), 2))
        p.setBrush(qt.theme_color("surface0"))
        p.drawRoundedRect(body, 10, 10)
        font = p.font()
        font.setBold(True)
        p.setFont(font)
        p.setPen(qt.text_color("accent"))
        title = p.fontMetrics().elidedText(self.title, Qt.TextElideMode.ElideRight, WIDTH - 24)    # длинное имя — с «…», а не обрезано
        p.drawText(QRectF(12, 0, WIDTH - 24, HEAD), Qt.AlignmentFlag.AlignVCenter, title)
        font.setBold(False)
        p.setFont(font)
        for name, kind, is_input, at in self.ports():
            p.setPen(qt.theme_color("text"))
            if kind in DOWN:                    # поток сверху/снизу: подпись не нужна, кружок по центру края
                self._dot(p, kind, at)
                continue
            side = Qt.AlignmentFlag.AlignLeft if is_input else Qt.AlignmentFlag.AlignRight
            p.drawText(QRectF(14, at.y() - ROW / 2, WIDTH - 28, ROW), side | Qt.AlignmentFlag.AlignVCenter, name)
            self._dot(p, kind, at)
        self._notes(p)
        if self.picture:
            place = QRectF((WIDTH - PICTURE) / 2, self.plain, PICTURE, PICTURE)
            p.setRenderHint(p.RenderHint.SmoothPixmapTransform)
            p.fillRect(place, qt.theme_color("crust"))
            p.drawImage(place, self.picture)
        self._debug(p)

    @staticmethod
    def _dot(p, kind, at):
        """Кружок порта цвета его типа."""
        p.setPen(QPen(qt.theme_color("crust"), 1.5))
        p.setBrush(QColor(COLORS.get(kind, ASSET if kind.startswith("asset:") else COLORS["any"])))
        p.drawEllipse(at, RADIUS, RADIUS)

    def _notes(self, p):
        """Методы интерфейса: нарисованный — галочкой, ненарисованный — подсказкой, что поставить."""
        y = HEAD + 4 + ROW * rows(self.inputs, self.outputs)
        for method, drawn in self.notes:
            p.setPen(qt.theme_color("green" if drawn else "yellow"))
            text = p.fontMetrics().elidedText(tr("logic.promise_drawn" if drawn else "logic.promise_missing").format(method),
                                              Qt.TextElideMode.ElideRight, WIDTH - 28)
            p.drawText(QRectF(14, y, WIDTH - 28, ROW), Qt.AlignmentFlag.AlignVCenter, text)
            y += ROW

    def _debug(self, p):
        """Красная точка остановки слева сверху и значения входов справа от их имён."""
        if self.breakpoint:
            p.setPen(Qt.PenStyle.NoPen)
            p.setBrush(qt.theme_color("red"))
            p.drawEllipse(QPointF(-2, -2), 7, 7)
        if self.values:
            p.setPen(qt.theme_color("yellow"))
            for name, _kind, is_input, at in self.ports():
                if is_input and name in self.values:
                    p.drawText(QRectF(at.x() + 70, at.y() - 10, WIDTH - 76, 20), Qt.AlignmentFlag.AlignVCenter, f"= {self.values[name]}")
    def itemChange(self, change, value):
        """Узел сдвинули — провода к нему перерисовать."""
        if change == QGraphicsItem.GraphicsItemChange.ItemPositionHasChanged:
            self.view.refresh_links(self.item_id)
        return super().itemChange(change, value)

    def mousePressEvent(self, e):
        """Нажали на кружок — начать провод; иначе обычное выделение и перетаскивание узла."""
        port = self.port_at(e.pos())
        if port and e.button() == Qt.MouseButton.LeftButton:
            self.view.start_wire(self, port)
            e.accept()
        else:
            super().mousePressEvent(e)

    def mouseMoveEvent(self, e):
        """Тянут провод — узел стоит на месте; иначе двигается за мышью."""
        if not self.view.wire:              # тянут провод — сам узел стоит на месте
            super().mouseMoveEvent(e)

    def mouseReleaseEvent(self, e):
        """Отпустили — записать новые места узлов в документ (с Ctrl+Z)."""
        super().mouseReleaseEvent(e)
        self.view.commit_positions()


class LinkItem(QGraphicsPathItem):
    """Провод между двумя кружками. QGraphicsPathItem — готовый элемент «линия по пути»."""
    kind = "link"

    def __init__(self, view, item_id, data):
        super().__init__()
        self.view = view
        self.item_id = item_id
        self.ends = data
        self.value = ""
        self.setFlag(QGraphicsItem.GraphicsItemFlag.ItemIsSelectable)
        self.setZValue(-1)

    def show_value(self, text):
        """Игра встала на точке остановки: что сейчас течёт по проводу — подписью посередине (app/logic_debugger.py)."""
        self.prepareGeometryChange()
        self.value = text
        self.update()

    def load(self, data):
        """Показать провод. Кружка на конце больше нет (у метода убрали параметр) — провод не рисуется, но не удаляется."""
        self.ends = data
        nodes = self.view.items_by_id
        (a, out), (b, inp) = data["from"], data["to"]
        whole = a in nodes and b in nodes and out in nodes[a].outputs and inp in nodes[b].inputs
        self.setVisible(whole)                          # у метода убрали параметр, а провод к нему был: не рисуем
        if whole:
            kind = nodes[a].outputs[out]
            self.color = QColor(COLORS.get(kind, ASSET if kind.startswith("asset:") else COLORS["any"]))
            self.setPath(curve(nodes[a].port_point(out, False), nodes[b].port_point(inp, True), kind in DOWN))

    def shape(self):
        """Область, по которой щелчок попадает в провод: полоса 14 точек вдоль линии, а не тонкая линия."""
        stroker = QPainterPathStroker()
        stroker.setWidth(14)
        return stroker.createStroke(self.path())

    def boundingRect(self):
        """Где провод рисует себя; шире, если на нём подпись значения (при остановке отладчика)."""
        grow = 120 if self.value else 8                 # подпись значения шире провода
        return super().boundingRect().adjusted(-grow, -24, grow, 24)

    def paint(self, p, _option, _widget=None):
        """Нарисовать провод (выделенный — толще и цветом акцента) и значение на нём, если игра остановлена."""
        p.setPen(QPen(qt.theme_color("accent") if self.isSelected() else self.color, 4 if self.isSelected() else 2.5))
        p.drawPath(self.path())
        if self.value:
            at = self.path().pointAtPercent(.5)
            box = QRectF(at.x() - 110, at.y() - 22, 220, 18)
            p.setPen(qt.theme_color("yellow"))
            p.drawText(box, Qt.AlignmentFlag.AlignCenter, self.value)

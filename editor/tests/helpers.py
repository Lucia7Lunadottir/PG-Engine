from PyQt6.QtCore import QPointF, Qt
from PyQt6.QtGui import QMouseEvent
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

LEFT, RIGHT = Qt.MouseButton.LeftButton, Qt.MouseButton.RightButton


def drag(widget, start, end, button=LEFT, steps=5, keys=Qt.KeyboardModifier.NoModifier):
    """Настоящее перетаскивание мышью (QTest не умеет двигать с нажатой кнопкой). keys — зажатые клавиши (Ctrl…)."""
    start, end = QPointF(start), QPointF(end)
    QTest.mousePress(widget, button, keys, start.toPoint())
    for index in range(1, steps + 1):
        pos = start + (end - start) * index / steps
        QApplication.sendEvent(widget, QMouseEvent(
            QMouseEvent.Type.MouseMove, pos, QPointF(widget.mapToGlobal(pos.toPoint())),
            Qt.MouseButton.NoButton, button, keys))
    QTest.mouseRelease(widget, button, keys, end.toPoint())


def pony(win):
    return next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")


def rows(win):
    """Строки «Иерархии» (окно — на C#): то, что редактор отдаёт ему командой hierarchy. {id: строка}."""
    return {row["id"]: row for row in win.hierarchy.state()["rows"]}


def entity_mime(ids):
    """То, что несёт перетаскивание объектов из «Иерархии»: их id."""
    from PyQt6.QtCore import QMimeData
    from pg_editor.core.mime import ENTITY
    data = QMimeData()
    data.setData(ENTITY, ",".join(ids).encode())
    return data


def run(_win, _command, **arguments):
    """Выполнить команду пульта — так же, как её просит окно редактора на C# (Bridge.Call)."""
    from pg_editor.app.remote_base import COMMANDS
    from pg_editor.app.remote_commands import RemoteCommands
    if not hasattr(_win, "_commands"):
        _win._commands = RemoteCommands(_win)
    return COMMANDS[_command](_win._commands, **arguments)


# --- поля «Свойств» -----------------------------------------------------------------------------------------
# Окно «Свойства» — на C# (engine/src/PG.Editor/Inspector); его виджеты проверяют test_inspector_widgets.py и InspectorTests.
# Остальным тестам нужно другое: «поменяли поле — что стало с документом и игрой». Для них поле — эта проба: она читает и
# пишет тем же путём, что и окно (InspectorLink.edits → Document.edit, с Ctrl+Z).
class _Emit:
    def __init__(self, act):
        self.emit = act


class FieldProbe:
    def __init__(self, win, group, field):
        self.win, self.group, self.field = win, group, field
        self.path = (*group.path, field.name)
        self.edited = _Emit(self.set)

    def set(self, value):
        """Записать значение у всех показанных записей, как правка поля в окне."""
        self.win.inspector.edits.patch(list(self.win.inspector.ids), self.path, value)

    def value(self):
        """Что показано в поле: значение у последней показанной записи."""
        from pg_editor.core import several
        records = self.win.doc.data[self.win.inspector.section]
        return several.at(records[self.win.inspector.ids[-1]], self.path)

    def visible(self):
        """Видно ли поле сейчас: по правилам его описания (when, unless), как их считает окно."""
        from pg_editor.core import schema, several
        records = self.win.doc.data[self.win.inspector.section]
        values = several.at(records[self.win.inspector.ids[-1]], self.group.path)
        return schema.visible(self.field, values if isinstance(values, dict) else {})


def groups(win):
    """Карточки «Свойств» для показанного: у объекта сцены — компоненты, у материала — его разделы…"""
    from pg_editor.app.inspector_sources import SOURCES
    panel = win.inspector
    panel.refresh()
    items = [win.doc.data[panel.section][record_key] for record_key in panel.ids]
    return list(SOURCES[panel.section].groups(items)) if items else []


def fields(win):
    """Все поля показанного: [(путь, проба)] — без заголовков разделов, кнопок и скрытых."""
    return [(probe.path, probe) for group in groups(win) for field in group.fields if field.kind not in ("hidden", "header", "button")
            for probe in [FieldProbe(win, group, field)]]


def field(win, name):
    """Поле по имени (последнему шагу пути)."""
    return next(probe for path, probe in fields(win) if path[-1] == name)


def shown_fields(win):
    """Имена полей, которые сейчас видны."""
    return {path[-1] for path, probe in fields(win) if probe.visible()}


def editors(win):
    """[(путь, редактор)] — настоящие редакторы полей редактора (widgets/fields.py: выбор файла, цвет, кривая, события…),
    те же, что стоят в окне «Свойства» виджетами. Значение — из документа, правка — в документ, как у окна."""
    from pg_editor.core import several
    from pg_editor.widgets.fields import EDITORS
    from PyQt6.QtWidgets import QVBoxLayout, QWidget
    panel = win.inspector
    made = []
    holder = QWidget(win)                   # поля стоят в окне редактора: им нужны фокус, колесо и перетаскивание, как на экране
    QVBoxLayout(holder)
    holder.setGeometry(0, 0, 420, 2000)
    holder.show()
    for group in groups(win):
        values = several.at(win.doc.data[panel.section][panel.ids[-1]], group.path)
        values = values if isinstance(values, dict) else {}
        for field in group.fields:
            if field.kind not in EDITORS:
                continue
            path = (*group.path, field.name)
            editor = EDITORS[field.kind](field)
            holder.layout().addWidget(editor)
            editor.setEnabled(not getattr(field, "locked", False))       # к полю подведён провод графа — оно только показывает
            editor.attach(panel)
            editor.set_value(values.get(field.name, field.default))
            editor.edited.connect(lambda value, path=path: panel.edits.patch(list(panel.ids), path, value))
            made.append((path, editor))
    win.field_editors = made                # держим: иначе Qt уберёт их вместе с сигналами
    if not getattr(win, "field_sync", False):   # документ поменялся (правка, отмена) — поля показывают новое, как в окне
        win.field_sync = True
        win.doc.changed.connect(lambda section, _ids: _show_again(win, section))
    return made


def _show_again(win, section):
    from PyQt6 import sip
    from pg_editor.core import several
    panel = win.inspector
    if section != panel.section or not panel.ids or panel.ids[-1] not in win.doc.data[section]:
        return
    record = win.doc.data[section][panel.ids[-1]]
    for path, editor in getattr(win, "field_editors", ()):
        value = several.at(record, path)
        if value is not None and not sip.isdeleted(editor):
            editor.set_value(value)


# --- узлы графа ---------------------------------------------------------------------------------------------
class NodeProbe:
    """Узел графа, как его видит окно графа на C#: вид, кружки, заголовок. Само окно проверяет test_graph_window.py."""

    def __init__(self, link, item_id):
        record = link.nodes()[item_id]
        self.item_id = item_id
        self.kind = record["type"]
        self.inputs, self.outputs = link.edits.ports(item_id)
        self.title = link.shown.title(record)
        self.height = link.edits.height(record)


def node_probes(link):
    """Узлы открытого графа: {id: NodeProbe}. link — связка графа (win.shader_page, page.editor)."""
    return {item_id: NodeProbe(link, item_id) for item_id in link.nodes()}


def bare_scene(win):
    """Только мир на картинке «Сцены»: без пометок редактора (кубик осей, подсказка, имя, значки света и камер, ручки).
    Их рисует движок поверх кадра (её решение 16.12), а тесты, которые считают точки мира, их видеть не должны."""
    for kind in ("axes", "hints", "names", "lights", "cameras", "handles"):
        win.viewport.gizmos.set(kind, False)


def raised(values, center, point, radius, height):
    """Земля с холмом в точке мира point (прямо в сетке высот, без кисти — кисть в движке): для подготовки тестов."""
    import numpy
    from pg_editor.core.land import terrain
    side = terrain.side_of(values)
    line = numpy.linspace(-values["Size"] / 2, values["Size"] / 2, side)
    d2 = ((line[None, :] + center.x() - point.x()) ** 2 + (line[:, None] + center.z() - point.z()) ** 2) / radius ** 2
    heights = terrain.heights_of(values["Heights"], side) + numpy.clip(1 - d2, 0, 1) ** 2 * height
    return {**values, "Heights": terrain.encoded(heights.astype("<f4"))}


def spotted(values, center, point, radius, layer):
    """Земля с пятном краски слоя layer (с нуля) в точке мира point — без кисти, для подготовки тестов."""
    import numpy
    from pg_editor.core.land import terrain
    land = terrain.Terrain(values, center)
    xs, zs = land.axes()
    inside = (xs[None, :] - point.x()) ** 2 + (zs[:, None] - point.z()) ** 2 <= radius ** 2
    weights = land.paint.copy()
    weights[inside] = 0
    weights[inside, layer] = 255
    return terrain.painted(values, weights)

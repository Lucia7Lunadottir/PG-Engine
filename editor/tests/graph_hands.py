"""Руки для тестов окна графа (оно на C#, показано картинкой): где на экране узел и его кружки, и мышь по этим местам.
Окно стоит в своей вкладке, как у неё; ничего не делается в обход окна."""
from PyQt6.QtCore import QPoint, QPointF, Qt
from PyQt6.QtGui import QContextMenuEvent, QMouseEvent, QWheelEvent
from PyQt6.QtWidgets import QApplication

from test_engine import wait

WIDTH, HEAD, ROW = 190, 34, 26          # размеры узла — как в GraphLayout.cs
LEFT, RIGHT, MIDDLE = Qt.MouseButton.LeftButton, Qt.MouseButton.RightButton, Qt.MouseButton.MiddleButton
NONE = Qt.KeyboardModifier.NoModifier


class GraphHands:
    def __init__(self, win, section):
        self.win = win
        self.link = {"shader": win.shader_page, "vfx": win.vfx_page, "graph": win.graph_page, "logic": win.logic_graph}[section]
        wait(lambda: f"builtin:{section}" in win.extensions.windows.views, 30000)
        self.view = win.extensions.windows.views[f"builtin:{section}"]

    # --- что нарисовано ---------------------------------------------------------------------------------
    def texts(self):
        return [draw["text"] for draw in self.view.picture.draws if draw.get("text")]

    def box_of(self, text, last=False):
        """Рамка надписи на экране (первой с таким текстом или последней)."""
        found = [draw["box"] for draw in self.view.picture.draws if draw.get("text") == text]
        assert found, (text, self.texts()[:60])
        return found[-1 if last else 0]

    def middle_of(self, text):
        """Середина надписи на экране: щёлкнуть по кнопке или строке списка."""
        x, y, width, height = self.box_of(text)
        return QPointF(x + width / 2, y + height / 2)

    def node(self, item_id):
        return next(node for node in self.link.state()["nodes"] if node["id"] == item_id)

    def id_of(self, kind):
        return next(node_key for node_key, node in self.link.nodes().items() if node["type"] == kind)

    def view_of_field(self):
        """Сдвиг и масштаб поля: по двум узлам, чьи заголовки видны (заголовок стоит в 12 точках поля от угла узла)."""
        placed = []
        for node in self.link.state()["nodes"]:
            boxes = [draw["box"] for draw in self.view.picture.draws if draw.get("text") == node["title"]] if node["look"] in ("", "group") else []
            if len(boxes) == 1:
                placed.append((node, boxes[0]))
        (a, box_a), (b, box_b) = placed[0], placed[-1]
        zoom = 1.0 if a is b or a["x"] == b["x"] else (box_b[0] - box_a[0]) / (b["x"] - a["x"])
        middle = box_a[1] + box_a[3] / 2             # строка заголовка стоит посередине его полосы (HEAD)
        return zoom, box_a[0] - (a["x"] + 12) * zoom, middle - (a["y"] + HEAD / 2) * zoom

    def at(self, x, y):
        """Точка поля → точка окна."""
        zoom, pan_x, pan_y = self.view_of_field()
        return QPointF(pan_x + x * zoom, pan_y + y * zoom)

    def title_at(self, item_id):
        node = self.node(item_id)
        return self.at(node["x"] + WIDTH / 2, node["y"] + HEAD / 2)

    def port_at(self, item_id, name, is_input):
        """Кружок: выходы идут первыми сверху вниз справа, под ними входы слева."""
        node = self.node(item_id)
        outputs = [output[0] for output in node["outputs"] if output[1] != "particles"]
        inputs = [input[0] for input in node["inputs"] if input[1] != "particles"]
        row = len(outputs) + inputs.index(name) if is_input else outputs.index(name)
        return self.at(node["x"] + (0 if is_input else WIDTH), node["y"] + HEAD + ROW / 2 + 4 + ROW * row)

    # --- мышь -------------------------------------------------------------------------------------------
    def _mouse(self, kind, at, button, held, keys=NONE):
        event = QMouseEvent(kind, QPointF(at), self.view.mapToGlobal(QPointF(at)), button, held, keys)
        QApplication.sendEvent(self.view, event)

    def press(self, at, button=LEFT, keys=NONE):
        self._mouse(QMouseEvent.Type.MouseMove, at, Qt.MouseButton.NoButton, Qt.MouseButton.NoButton)
        self._mouse(QMouseEvent.Type.MouseButtonPress, at, button, button, keys)

    def move(self, at, button=LEFT):
        self._mouse(QMouseEvent.Type.MouseMove, at, Qt.MouseButton.NoButton, button)

    def release(self, at, button=LEFT):
        self._mouse(QMouseEvent.Type.MouseButtonRelease, at, button, Qt.MouseButton.NoButton)

    def drag(self, start, end, button=LEFT, keys=NONE):
        self.press(start, button, keys)
        self.move((start + end) / 2, button)
        self.move(end, button)
        self.release(end, button)

    def click(self, at, keys=NONE):
        self.press(at, LEFT, keys)
        self.release(at)

    def right_click(self, at):
        self._mouse(QMouseEvent.Type.MouseButtonPress, at, RIGHT, RIGHT)
        self._mouse(QMouseEvent.Type.MouseButtonRelease, at, RIGHT, Qt.MouseButton.NoButton)
        QApplication.sendEvent(self.view, QContextMenuEvent(QContextMenuEvent.Reason.Mouse, at.toPoint(), self.view.mapToGlobal(at.toPoint())))

    def wheel(self, at, notches):
        event = QWheelEvent(QPointF(at), self.view.mapToGlobal(QPointF(at)), QPoint(), QPoint(0, int(120 * notches)), Qt.MouseButton.NoButton, NONE,
                            Qt.ScrollPhase.NoScrollPhase, False)
        QApplication.sendEvent(self.view, event)

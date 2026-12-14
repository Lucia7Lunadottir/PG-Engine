"""Отладчик «Логики» (её 11.12, «Логика» до production, пункт 4), как точки остановки в Blueprint.

F9 на выделенных узлах — красная точка: игра встанет на паузу, когда дойдёт до узла. Пересобирать ничего не нужно —
точки уходят в идущую игру сообщением (LogicTrace.SetBreaks), новой игре — при запуске. Встала — граф открывается на
узле, у его входов подписаны значения, которые пришли в этот миг. Дальше — кнопка паузы (продолжить) или шаг кадра.
Сама проверка в собранном C# — одна галочка на узел (logic_code.LogicGraph.hit), по замеру столько же, сколько код руками."""
from pathlib import Path

from PyQt6.QtCore import QObject

from ..engine import console_lines
from ..kit import tr


class LogicDebugger(QObject):
    def __init__(self, window, actions, page):
        super().__init__(window)
        self.window = window
        self.actions = actions
        self.page = page
        self.breaks = {}
        self.sent_to = None
        self.stopped_at = None
        page.editor.view.break_wanted.connect(self.toggle)
        page.editor.opened.connect(lambda _key: self._show())
        window.play.changed.connect(self._play_changed)
        console_lines.stopped.append(self._stopped)
        self.destroyed.connect(lambda: self._stopped in console_lines.stopped and console_lines.stopped.remove(self._stopped))

    def toggle(self, ids):
        """F9: поставить или снять точку на узлах открытого графа."""
        key = self.page.editor.file
        if not key:
            return
        chosen = self.breaks.setdefault(key, set())
        on = not all(i in chosen for i in ids)
        chosen.difference_update(ids)
        if on:
            chosen.update(ids)
        self._show()
        self._send(key)

    def _send(self, key):
        if session := self.window.play.session:
            session.send(type="logic_breaks", graph=key, nodes=sorted(self.breaks.get(key, ())))

    def _show(self):
        chosen = self.breaks.get(self.page.editor.file, set())
        for item_id, item in self.page.editor.view.items_by_id.items():
            if hasattr(item, "show_break"):
                item.show_break(item_id in chosen)

    def _play_changed(self):
        session = self.window.play.session
        if session is not None and session is not self.sent_to:      # новая игра — все точки ей, когда она будет готова слушать
            self.sent_to = session
            session.ready.connect(lambda _gpu: [self._send(key) for key in self.breaks])
        if session is None or not session.paused:                     # пошла дальше — подписи значений долой
            self._clear()

    def _clear(self):
        if self.stopped_at and (item := self.page.editor.view.items_by_id.get(self.stopped_at)) is not None:
            item.show_values({})
        for link in self.page.editor.view.items_by_id.values():
            if hasattr(link, "show_value"):
                link.show_value("")
        self.stopped_at = None

    def _stopped(self, graph, node, values, wires=None):
        """Игра встала на точке: пауза в редакторе, граф на узле, значения у входов и на проводах (переменные и их математика).
        Строку из «Консоли» слышат все окна: отвечает то, где игра идёт и где есть этот граф."""
        play = self.window.play
        project = self.window.workspace.project
        if play.session is None or not project or not (Path(project) / graph).is_file():
            return
        play.session.paused = True
        play.changed.emit()
        self.actions.open(Path(project) / graph)
        view = self.page.editor.view
        if (item := view.items_by_id.get(node)) is not None:
            self.window.doc.select("logic", [node])
            view.centerOn(item)
            item.show_values(values)
            self.stopped_at = node
        for wire, text in (wires or {}).items():
            if (link := view.items_by_id.get(wire)) is not None and hasattr(link, "show_value"):
                link.show_value(text)
        said = ", ".join(f"{k} = {v}" for k, v in values.items())
        self.page.tell(str(tr("logic.stopped")).format(item.title if item is not None else node, said))

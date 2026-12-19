"""Подсветка «Поведения» во время игры: игра раз в ~8 кадров говорит, в каком состоянии выделенный объект
(engine/src/PG.EditorHost/Play/PlayGame.cs, TellBehaviour), а вкладка «Граф» с этим файлом зажигает его узел.
За каким объектом следить, просит app/animator.py (команда watch по выделению в «Иерархии»)."""
from PyQt6.QtCore import QObject


class BehaviourWatch(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.session = None
        window.play.changed.connect(self._play_changed)

    def _play_changed(self):
        session = self.window.play.session
        if session is self.session:
            return
        if self.session is not None:
            self.window.graph_page.set_active([])          # игра кончилась — ничего не горит
        if session is not None:
            session.behaviour.connect(self.show)
        self.session = session

    def show(self, message):
        """Игра сказала, в каком состоянии объект: зажечь, если открыт его файл «Поведения»."""
        page = self.window.graph_page
        node = message.get("node", "")
        page.set_active([node] if node and message.get("graph") == page.file else [])

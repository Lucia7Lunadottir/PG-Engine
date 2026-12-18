"""Откуда «Сцена» берёт кадры: свой движок редактора или, пока идёт игра, живой мир игры (тот же процесс, что окно «Игра»).
Один мир на два окна, как в Unity: что двигает игра, видно и здесь (её 16.12: «два мира вместо одного»)."""
from PyQt6.QtCore import QTimer

from ..engine.editor_channel import EditorChannel
from .engine_tools import forget_told


class ViewportSource:
    """Подключает к окну «Сцена» нужный движок и переключает его при запуске и остановке игры."""

    def __init__(self, viewport, engine):
        self.viewport = viewport
        self.home = engine                      # свой движок «Сцены»
        self.playing = False
        self._links = []
        if engine:
            self._link(engine)

    def _link(self, engine):
        view = self.viewport
        links = [(engine.frame, view._show_frame),
                 (engine.ready, lambda _device: (forget_told(view), view._scene_changed())),
                 (engine.again, lambda message: QTimer.singleShot(15 if message.get("soon") else 150, view.refresh)),
                 (engine.lost, lambda _reason: view._show_frame(None)),
                 (engine.tool_grab, lambda message: hasattr(view.tool, "engine") and view.tool.engine.grabbed(message)),
                 (engine.tool_change, lambda message: hasattr(view.tool, "engine") and view.tool.engine.changed(message))]
        for signal, slot in links:
            signal.connect(slot)
        self._links = links

    def watch(self, session):
        """Игра идёт — живой мир игры; None — снова свой движок."""
        view = self.viewport
        if (session is None) == (not self.playing):
            return
        if self.playing:
            view.engine.close()
        engine = EditorChannel(session) if session else self.home
        for signal, slot in self._links:
            try:
                signal.disconnect(slot)
            except TypeError:
                pass                            # процесс уже ушёл
        view.tool.cancel()
        view.engine = view.context.engine = engine
        self.playing = session is not None
        view.image, view.requested = None, None
        forget_told(view)
        if engine:
            self._link(engine)
        view._scene_changed()

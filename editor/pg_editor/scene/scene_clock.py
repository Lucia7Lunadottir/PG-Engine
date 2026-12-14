"""Время «Сцены»: обновлять постоянно, пауза, заново (её просьба 10.12).

Обычно «Сцена» просит у движка кадр, только когда что-то поменяли: так редактор не грузит видеокарту зря. Тогда вода,
ветер в листве и частицы стоят. «Обновлять постоянно» (как Always Refresh в Unity) — пришёл кадр, через FRAME_MS просим
следующий. «Пауза» замораживает время сцены в движке (SceneTime.cs): кадры идут, а частицы и Time шейдеров стоят.
«Заново» запускает все частицы и VFX сначала."""
from PyQt6.QtCore import QObject, QTimer, pyqtSignal

FRAME_MS = 16                   # не чаще 60 кадров в секунду: редактору нужно ещё и отвечать на мышь


class SceneClock(QObject):
    changed = pyqtSignal()

    def __init__(self, viewport, engine):
        super().__init__(viewport)
        self.viewport = viewport
        self.engine = engine
        self.always = False
        self.paused = False
        self.timer = QTimer(self, singleShot=True, interval=FRAME_MS)
        self.timer.timeout.connect(self._next)
        if engine:
            engine.frame.connect(self._frame_came)
            engine.ready.connect(self._tell)            # движок перезапустился: напомнить про паузу

    def set_always(self, on):
        self.always = on
        if on:
            self._next()
        self.changed.emit()

    def set_paused(self, on):
        self.paused = on
        self._tell()
        self.viewport.refresh()
        self.changed.emit()

    def restart(self):
        if self.engine:
            self.engine.send(type="scene_time", restart=True)
        self.viewport.refresh()

    def _tell(self, *_):
        if self.engine:
            self.engine.send(type="scene_time", paused=self.paused)

    def _frame_came(self, _image):
        if self.always and not self.timer.isActive():
            self.timer.start()

    def _next(self):
        """Следующий кадр — только пока «Сцену» видно: на вкладке Game или в свёрнутом окне не нужен."""
        if self.always and self.viewport.isVisible():
            self.viewport.refresh()

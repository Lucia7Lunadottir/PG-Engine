"""Кнопки времени «Сцены» (её 10.12): обновлять постоянно — кадры идут сами; пауза — время сцены стоит; заново."""
from PyQt6.QtCore import QObject, pyqtSignal

from pg_editor.scene.scene_clock import SceneClock


class FakeEngine(QObject):
    frame, ready = pyqtSignal(object), pyqtSignal(object)

    def __init__(self):
        super().__init__()
        self.sent = []

    def send(self, **message):
        self.sent.append(message)


class FakeView(QObject):
    def __init__(self):
        super().__init__()
        self.asked, self.visible = 0, True

    def refresh(self):
        self.asked += 1

    def isVisible(self):
        return self.visible


def test_always_asks_next_frame_only_when_on():
    view, engine = FakeView(), FakeEngine()
    clock = SceneClock(view, engine)
    engine.frame.emit(None)
    assert not clock.timer.isActive()                  # выключено: кадры только по правке
    clock.set_always(True)
    engine.frame.emit(None)
    assert clock.timer.isActive()
    before = view.asked
    clock.timer.timeout.emit()
    assert view.asked == before + 1
    view.visible = False                               # вкладка не видна — кадры не нужны
    clock.timer.timeout.emit()
    assert view.asked == before + 1


def test_pause_and_restart_go_to_engine_and_pause_survives_restart_of_engine():
    view, engine = FakeView(), FakeEngine()
    clock = SceneClock(view, engine)
    clock.set_paused(True)
    clock.restart()
    engine.ready.emit("vulkan")
    assert engine.sent == [{"type": "scene_time", "paused": True}, {"type": "scene_time", "restart": True}, {"type": "scene_time", "paused": True}]


def test_scene_page_can_be_narrow(win):
    """Её 10.12: «ширина не меняется у SceneView» — строка инструментов не держит ширину «Сцены»: прокручивается вбок."""
    page = win.scene_page
    assert page.minimumSizeHint().width() < 500, page.minimumSizeHint().width()
    page.resize(420, 400)
    assert page.width() <= 430

"""Связывает окно Timeline с «Проектом» и сценой: открыть и создать .pgtimeline, показать кадр в сцене."""
from pathlib import Path

from PyQt6.QtCore import QObject, Qt
from PyQt6.QtWidgets import QDockWidget

from ..core.anim.timeline_model import TimelineModel
from ..kit import call, tr
from ..panels.project.panel import free_path
from ..panels.timeline.panel import TimelinePanel


class TimelineLink(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.panel = window.timeline = TimelinePanel(window.doc)
        dock = QDockWidget()
        dock.setObjectName("timeline")
        call(dock.setWindowTitle, tr("panel.timeline"))
        dock.setWidget(self.panel)
        window.addDockWidget(Qt.DockWidgetArea.BottomDockWidgetArea, dock)
        window.tabifyDockWidget(window.docks["animation"], dock)
        window.docks["timeline"] = dock
        window.docks["project"].raise_()
        window.files.open_timeline.connect(self.open)
        window.files.timeline_requested.connect(self.new)
        window.workspace.project_opened.connect(self._project)
        self.panel.preview.connect(self._preview)
        self.panel.tween_handles.connect(self._tween_handles)

    def _project(self, folder):
        self.panel.project = Path(folder)
        self.panel.close_file()

    def open(self, path):
        self.panel.project = Path(self.window.workspace.project or Path(path).parent)
        self.panel.open(path)
        self.window.docks["timeline"].show()
        self.window.docks["timeline"].raise_()

    def new(self, folder):
        path = free_path(folder, str(tr("timeline.name")), ".pgtimeline")
        TimelineModel().write(path)
        self.window.files.rename(str(path))
        self.open(str(path))

    def _tween_handles(self, chosen):
        """Конец клипа Tween — цель ручек «Сцены» (scene/tween_end.py); None — ручки снова двигают объекты."""
        from ..scene.tween_end import TweenEnd
        panel = self.panel
        context = self.window.viewport.context
        context.tween = None if chosen is None or panel.model is None else TweenEnd(
            self.window.doc, lambda: panel.model, *chosen, changed=lambda: (panel._save(), panel._show(), self.window.viewport.update()))
        self.window.viewport.update()

    def _preview(self, data, time):
        engine = self.window.engine
        if not engine:
            return
        engine.flush()
        if data is None:
            engine.send(type="timeline")
        else:
            chosen = self.window.doc.selection.get("scene") or [""]
            engine.send(type="timeline", timeline=data, time=time, director=chosen[0], playing=self.panel.playing)
        self.window.viewport.refresh()
        self.window.game_view.wake()            # тот же мир: окно Game тоже показывает этот момент

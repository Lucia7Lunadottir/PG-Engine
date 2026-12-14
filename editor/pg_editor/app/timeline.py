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
        self.director = ""                      # объект с Director, чей Timeline открыт выделением: на нём играет предпросмотр
        window.doc.selected.connect(lambda section: section == "scene" and self.follow_selection())
        dock.visibilityChanged.connect(lambda shown: shown and self.follow_selection())
        self.panel.preview.connect(self._preview)
        self.panel.opened.connect(lambda: window.extensions.note_selection())      # окну Timeline на C# — показать тот же файл
        self.panel.tween_handles.connect(self._tween_handles)

    def _project(self, folder):
        self.panel.project = Path(folder)
        self.panel.close_file()

    def follow_selection(self):
        """Выделили объект с Director — окно Timeline показывает его Timeline, как в Unity (её 14.12). Только пока окно
        на виду: открытый Timeline сразу показывает в сцене свой момент, а с закрытой вкладкой это было бы неожиданно."""
        chosen = self.window.doc.selection.get("scene") or []
        project = self.window.workspace.project
        on_screen = self.panel.isVisible() and not self.panel.visibleRegion().isEmpty()     # вкладка, закрытая соседней, тоже «visible»
        if len(chosen) != 1 or not project or not on_screen:
            return
        entity = self.window.doc.data["scene"].get(chosen[0], {})
        file = entity.get("components", {}).get("Director", {}).get("Timeline", "")
        path = Path(project) / file if file else None
        if path is None or not path.is_file():
            return
        self.director = chosen[0]
        if self.panel.path != path:
            self.panel.project = Path(project)
            self.panel.open(path)

    def open(self, path):
        self.director = ""                      # открыли файл из «Проекта»: предпросмотр — на выделенном объекте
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
            self.window.doc, lambda: panel.model, *chosen, changed=lambda: (panel.save(), panel._show(), self.window.viewport.update()))
        self.window.viewport.update()

    def preview(self, data, time, playing=False):
        """Показать момент Timeline в сцене: просит окно Timeline на C# (команда timeline_preview)."""
        self._preview(data, time, playing)

    def _preview(self, data, time, playing=None):
        engine = self.window.engine
        if not engine:
            return
        engine.flush()
        if data is None:
            engine.send(type="timeline")
        else:
            chosen = self.window.doc.selection.get("scene") or [""]
            # дорожки без своего объекта играют на объекте Director: том, чей Timeline открыт, иначе на выделенном
            director = self.director if self.director in self.window.doc.data["scene"] else chosen[0]
            now_playing = self.panel.playing if playing is None else playing
            engine.send(type="timeline", timeline=data, time=time, director=director, playing=now_playing)
        self.window.viewport.refresh()
        self.window.game_view.wake()            # тот же мир: окно Game тоже показывает этот момент

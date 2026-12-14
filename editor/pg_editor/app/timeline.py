"""Связывает окно Timeline (оно на C#: engine/src/PG.Editor/Timeline) с «Проектом» и сценой: какой файл открыт,
создать новый .pgtimeline, показать момент в сцене, ручки конца Tween."""
import json
from pathlib import Path

from PyQt6.QtCore import QObject

from ..core.anim.tween_clip import TimelineFile
from ..kit import tr
from ..panels.project.panel import free_path

VIEW = "builtin:timeline"           # имя окна Timeline у окон на C# (app/extension_windows.py)


class TimelineLink(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.path = None                        # открытый .pgtimeline: его показывает окно Timeline
        self.director = ""                      # объект с Director, чей Timeline открыт выделением: на нём играет предпросмотр
        window.files.open_timeline.connect(self.open)
        window.files.timeline_requested.connect(self.new)
        window.workspace.project_opened.connect(lambda _folder: self.close_file())
        window.doc.selected.connect(lambda section: section == "scene" and self.follow_selection())

    def _dock(self):
        """Вкладка окна Timeline; None — окна на C# ещё не запущены."""
        return self.window.extensions.windows.docks.get(VIEW)

    def _show(self, path):
        """Этот файл теперь открыт: сказать окну Timeline."""
        self.path = path
        self.window.extensions.note_selection()

    def follow_selection(self):
        """Выделили объект с Director — окно Timeline показывает его Timeline, как в Unity (её 14.12). Только пока окно
        на виду: открытый Timeline сразу показывает в сцене свой момент, а с закрытой вкладкой это было бы неожиданно."""
        chosen = self.window.doc.selection.get("scene") or []
        project = self.window.workspace.project
        dock = self._dock()
        on_screen = dock is not None and dock.isVisible() and not dock.widget().visibleRegion().isEmpty()     # вкладка, закрытая соседней, тоже «visible»
        if len(chosen) != 1 or not project or not on_screen:
            return
        entity = self.window.doc.data["scene"].get(chosen[0], {})
        file = entity.get("components", {}).get("Director", {}).get("Timeline", "")
        path = Path(project) / file if file else None
        if path is None or not path.is_file():
            return
        self.director = chosen[0]
        if self.path != path:
            self._show(path)

    def open(self, path):
        """Открыть файл из «Проекта»: предпросмотр — на выделенном объекте."""
        self.director = ""
        self._show(Path(path))
        if dock := self._dock():
            dock.show()
            dock.raise_()

    def close_file(self):
        """Ничего не открыто: сцена снова такая, как в файле сцены."""
        self.path = None
        self.tween_end(-1, -1, False)
        self.preview(None, 0.0)
        self.window.extensions.note_selection()

    def new(self, folder):
        path = free_path(folder, str(tr("timeline.name")), ".pgtimeline")
        Path(path).write_text(json.dumps({"format": 1, "length": 10.0, "tracks": []}, indent=1), encoding="utf-8")
        self.window.files.rename(str(path))
        self.open(str(path))

    def tween_end(self, track, item, on):
        """Конец клипа Tween — цель ручек «Сцены» (scene/tween_end.py); on = False — ручки снова двигают объекты."""
        from ..scene.tween_end import TweenEnd
        context = self.window.viewport.context
        if not on or self.path is None:
            context.tween = None
        else:
            file = TimelineFile(self.path)

            def changed():
                file.write()
                self.window.extensions.note_selection()     # окно Timeline возьмёт новое из файла
                self.window.viewport.update()
            context.tween = TweenEnd(self.window.doc, lambda: file, track, item, changed=changed)
        self.window.viewport.update()

    def preview(self, data, time, playing=False):
        """Показать момент Timeline в сцене и окне Game (тот же мир); data = None — вернуть сцену."""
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
            engine.send(type="timeline", timeline=data, time=time, director=director, playing=playing)
        self.window.viewport.refresh()
        self.window.game_view.wake()            # тот же мир: окно Game тоже показывает этот момент

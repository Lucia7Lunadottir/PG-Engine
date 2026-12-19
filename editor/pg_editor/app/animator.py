"""Файлы контроллеров для окна «Аниматор» и его связь с идущей игрой. Само окно — на C# (engine/src/PG.Editor/Animators),
что оно показывает — app/animator_link.py. Файлы читаются и пишутся, как у Shader Graph (app/graphs.py)."""
from pathlib import Path

from PyQt6.QtCore import QTimer

from ..core import component_ops
from ..core.anim import controller_graph
from ..core.assets import controller_files, glb
from ..core.unity import unity_controller
from ..core.document import write_file
from .graphs import GraphActions
from ..kit import tr
from ..core.log import log
from ..core.free_name import free_path

UNITY = ".controller"


class AnimatorActions(GraphActions):
    """Контроллеры — графы «Аниматор»: открываются, правятся и сохраняются, как файлы Shader Graph (app/graphs.py)."""
    files = controller_files
    words = "animator"

    def __init__(self, window):
        super().__init__(window.doc, window.workspace, window.animator, lambda: window.tabs.setCurrentWidget(window.animator.host))
        self.window = window
        self.panel = window.animator
        self.watched = None
        self.panel.new_wanted.connect(self.new_controller)
        self.panel.open_wanted.connect(self.open_key)
        self.panel.list_wanted.connect(self._list)
        self.doc.selected.connect(lambda section: section == "scene" and self._selected())
        window.play.changed.connect(self._play_changed)
        self.doc.changed.connect(lambda section, ids: section == "scene" and self._translate(ids))

    @property
    def project(self):
        return Path(self.workspace.project).resolve() if self.workspace.project else None

    def _opened(self, folder):
        super()._opened(folder)
        self.panel.project = folder
        self._list()

    def _list(self):
        project = self.project
        files = sorted(path for path in project.rglob(f"*{controller_files.SUFFIX}") if not any(x.startswith(".") for x in path.relative_to(project).parts)) if project else ()
        self.panel.show_files([file.relative_to(project).as_posix() for file in files])

    def open_key(self, key):
        """Открыть в окне; файл читается в документ (старый вид — переводится) и дальше правится с Ctrl+Z."""
        if not key:
            return self.panel.open_file("")
        self._read(key)

    def open(self, key):
        """Прежнее имя: открыть контроллер по пути от папки проекта."""
        self.open_key(key)

    def open_file(self, path):
        """Двойной щелчок в «Проекте»: свой контроллер открыть, контроллер Unity — сначала перевести."""
        path = Path(path).resolve()
        if path.suffix.lower() == UNITY:
            path = self.bring_unity(path)
        if path is not None:
            self._list()
            self.open_key(path.relative_to(self.project).as_posix())
            self.window.tabs.setCurrentWidget(self.panel.host)

    def bring_unity(self, path):
        """Перевести .controller из Unity. Уже переведённый не трогаем: в нём могут быть правки."""
        target = path.with_suffix(controller_files.SUFFIX)
        if target.exists():
            return target
        try:
            controller, lost = unity_controller.convert(path, self.project)
            write_file(target, controller_graph.to_graph(controller))
        except (OSError, ValueError) as error:
            self.workspace.error("animator.bad", error)
            return None
        log.info("%s %s", tr("animator.converted"), target.relative_to(self.project))
        if lost:
            log.warning("%s %s", tr("animator.lost"), ", ".join(sorted(lost)))
        return target

    def _translate(self, ids):
        """В поле Controller выбрали контроллер Unity: перевести и подставить перевод."""
        for item_id in ids:
            item = self.doc.data["scene"].get(item_id)
            key = item["components"].get("Animator", {}).get("Controller", "") if item else ""
            if isinstance(key, str) and key.endswith(UNITY) and self.project and (self.project / key).exists():
                QTimer.singleShot(0, lambda entity_id=item_id, key=key: self._put_translated(entity_id, key))

    def _put_translated(self, entity_id, key):
        path = self.bring_unity(self.project / key)
        item = self.doc.data["scene"].get(entity_id)
        if path and item and item["components"].get("Animator", {}).get("Controller") == key:
            component_ops.write(self.doc, [entity_id], "Animator", {"Controller": path.relative_to(self.project).as_posix()})

    def new_controller(self):
        """«Новый контроллер»: в папке Animations, сразу открыт; выделенный объект получает Animator с ним."""
        if not self.project:
            return self.workspace.explain("assets.no_project")
        folder = self.project / "Animations"
        try:
            folder.mkdir(exist_ok=True)
            path = free_path(folder, str(tr("animator.name_new")), controller_files.SUFFIX)
            controller_files.save(path, controller_files.starter())
        except OSError as error:
            return self.workspace.error("file.save_failed", error)
        key = path.relative_to(self.project).as_posix()
        for entity_id in self.doc.selection["scene"][-1:]:
            if not self.doc.data["scene"][entity_id]["folder"]:
                component_ops.add(self.doc, [entity_id], "Animator")
                component_ops.write(self.doc, [entity_id], "Animator", {"Controller": key})
        self._list()
        self.open_key(key)

    def bones(self):
        """Кости модели, у которой этот контроллер; выделенная — первая."""
        scene = self.doc.data["scene"]
        for entity_id in [*self.doc.selection["scene"], *scene]:
            parts = scene[entity_id]["components"]
            model = parts.get("MeshRenderer", {}).get("Model", "")
            if model and parts.get("Animator", {}).get("Controller") == self.panel.key:
                try:
                    return glb.bones(self.project / model)
                except (OSError, ValueError):
                    continue
        return []

    # --- идущая игра --------------------------------------------------------------------------
    def _selected(self):
        """Выделили персонажа — показать его контроллер."""
        for entity_id in self.doc.selection["scene"][-1:]:
            key = self.doc.data["scene"][entity_id]["components"].get("Animator", {}).get("Controller", "")
            if key and self.project and key != self.panel.key and (self.project / key).exists():
                self.open(key)
        self._watch()

    def _watch(self):
        session = self.window.play.session
        ids = self.doc.selection["scene"][-1:] or [entity_id for entity_id, entity in self.doc.data["scene"].items() if entity["components"].get("Animator", {}).get("Controller") == self.panel.key][:1]
        if session and ids:
            session.send(type="watch", id=ids[0])

    def _play_changed(self):
        session = self.window.play.session
        if session is not None and session is not self.watched:
            session.animator.connect(self.panel.show_live)
            session.ready.connect(lambda _device: QTimer.singleShot(0, self._watch))
        elif session is None and self.watched is not None:
            self.panel.stop_live()
        self.watched = session

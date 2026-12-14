"""Связывает окно «Аниматор» с файлами и движком."""
from pathlib import Path

from PyQt6.QtCore import QObject, QTimer

from ..core import component_ops
from ..core.anim import controller as ctl
from ..core.assets import glb
from ..core.unity import unity_controller
from ..core.document import write_file
from ..kit import tr
from ..panels.animator.mask import MaskDialog
from ..panels.console.panel import log
from ..panels.project.panel import free_path

UNITY = ".controller"


class AnimatorActions(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.doc = window.doc
        self.workspace = window.workspace
        self.panel = window.animator
        self.watched = None
        self.workspace.project_opened.connect(self._opened)
        self.workspace.saving.connect(self._save)
        self.panel.new_wanted.connect(self.new)
        self.panel.open_wanted.connect(self.open)
        self.panel.list_wanted.connect(self._list)
        self.panel.lists.mask_wanted.connect(self.ask_mask)
        self.doc.selected.connect(lambda s: s == "scene" and self._selected())
        window.play.changed.connect(self._play_changed)
        self.doc.changed.connect(lambda section, ids: section == "scene" and self._translate(ids))

    @property
    def project(self):
        return Path(self.workspace.project).resolve() if self.workspace.project else None

    def _opened(self, folder):
        self.panel.project = folder
        self.panel.open("")
        self._list()

    def _list(self):
        project = self.project
        files = sorted(p for p in project.rglob(f"*{ctl.SUFFIX}") if not any(x.startswith(".") for x in p.relative_to(project).parts)) if project else ()
        self.panel.show_files([p.relative_to(project).as_posix() for p in files])

    def _save(self):
        if self.project:
            for key, controller in self.doc.data["controllers"].items():
                write_file(self.project / key, controller)

    def open(self, key):
        """Открыть в окне; файл читается в документ и дальше правится с Ctrl+Z."""
        if key and key not in self.doc.data["controllers"]:
            try:
                self.doc.data["controllers"][key] = ctl.load(self.project / key)
            except (OSError, ValueError) as error:
                return self.workspace.error("animator.bad", error)
        self.panel.open(key)

    def open_file(self, path):
        """Двойной щелчок в «Проекте»: свой контроллер открыть, контроллер Unity — сначала перевести."""
        path = Path(path).resolve()
        if path.suffix.lower() == UNITY:
            path = self.bring_unity(path)
        if path is not None:
            self._list()
            self.open(path.relative_to(self.project).as_posix())
            self.window.tabs.setCurrentWidget(self.panel)

    def bring_unity(self, path):
        """Перевести .controller из Unity. Уже переведённый не трогаем: в нём могут быть правки."""
        target = path.with_suffix(ctl.SUFFIX)
        if target.exists():
            return target
        try:
            controller, lost = unity_controller.convert(path, self.project)
            write_file(target, controller)
        except (OSError, ValueError) as error:
            self.workspace.error("animator.bad", error)
            return None
        log.info("%s %s", tr("animator.converted"), target.relative_to(self.project))
        if lost:
            log.warning("%s %s", tr("animator.lost"), ", ".join(sorted(lost)))
        return target

    def _translate(self, ids):
        """В поле Controller выбрали контроллер Unity: перевести и подставить перевод."""
        for i in ids:
            item = self.doc.data["scene"].get(i)
            key = item["components"].get("Animator", {}).get("Controller", "") if item else ""
            if isinstance(key, str) and key.endswith(UNITY) and self.project and (self.project / key).exists():
                QTimer.singleShot(0, lambda i=i, key=key: self._put_translated(i, key))

    def _put_translated(self, i, key):
        path = self.bring_unity(self.project / key)
        item = self.doc.data["scene"].get(i)
        if path and item and item["components"].get("Animator", {}).get("Controller") == key:
            component_ops.write(self.doc, [i], "Animator", {"Controller": path.relative_to(self.project).as_posix()})

    def new(self):
        if not self.project:
            return self.workspace.explain("assets.no_project")
        folder = self.project / "Animations"
        try:
            folder.mkdir(exist_ok=True)
            path = free_path(folder, str(tr("animator.name_new")), ctl.SUFFIX)
            write_file(path, ctl.empty())
        except OSError as error:
            return self.workspace.error("file.save_failed", error)
        key = path.relative_to(self.project).as_posix()
        for i in self.doc.selection["scene"][-1:]:
            if not self.doc.data["scene"][i]["folder"]:
                component_ops.add(self.doc, [i], "Animator")
                component_ops.write(self.doc, [i], "Animator", {"Controller": key})
        self._list()
        self.open(key)

    def bones(self):
        """Кости модели, у которой этот контроллер; выделенная — первая."""
        scene = self.doc.data["scene"]
        for i in [*self.doc.selection["scene"], *scene]:
            parts = scene[i]["components"]
            model = parts.get("MeshRenderer", {}).get("Model", "")
            if model and parts.get("Animator", {}).get("Controller") == self.panel.key:
                try:
                    return glb.bones(self.project / model)
                except (OSError, ValueError):
                    continue
        return []

    def ask_mask(self, number):
        if not self.panel.controller:
            return
        dialog = MaskDialog(self.bones(), self.panel.controller["layers"][number]["mask"], self.panel)
        if dialog.exec():
            self.panel.set_mask(number, dialog.mask())

    # --- идущая игра --------------------------------------------------------------------------
    def _selected(self):
        """Выделили персонажа — показать его контроллер."""
        for i in self.doc.selection["scene"][-1:]:
            key = self.doc.data["scene"][i]["components"].get("Animator", {}).get("Controller", "")
            if key and self.project and key != self.panel.key and (self.project / key).exists():
                self.open(key)
        self._watch()

    def _watch(self):
        session = self.window.play.session
        ids = self.doc.selection["scene"][-1:] or [i for i, e in self.doc.data["scene"].items() if e["components"].get("Animator", {}).get("Controller") == self.panel.key][:1]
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

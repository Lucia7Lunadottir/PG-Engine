"""Связывает окно «Анимация» с файлами проекта и движком."""
import logging
from pathlib import Path
import subprocess

from PyQt6.QtCore import QObject

from ..core.anim import anim_clip, anim_fields
from ..core import component_ops
from ..core.assets import glb
from ..core.document import write_file
from ..kit import tr
from ..engine.process import HOST
from ..core.free_name import free_path
from .renames import relink

log = logging.getLogger("pg")


class AnimationActions(QObject):
    def __init__(self, doc, workspace, panel, viewport, engine):
        super().__init__(workspace)
        self.doc = doc
        self.workspace = workspace
        self.panel = panel
        self.viewport = viewport
        self.engine = engine
        workspace.project_opened.connect(self._opened)
        workspace.saving.connect(self._save)
        panel.new_wanted.connect(self.new)
        panel.open_wanted.connect(self.open)
        panel.convert_wanted.connect(self.convert)
        panel.preview.connect(self._preview)
        panel.info_wanted.connect(self._ask)
        if engine:
            engine.clip.connect(panel.told)

    def _opened(self, folder):
        self.panel.project = Path(folder)
        self.panel.open("")

    def _save(self):
        if self.workspace.project:
            for key, clip in self.doc.data["clips"].items():
                write_file(Path(self.workspace.project) / key, clip)

    def open(self, key):
        """Прочитать свой клип в документ: дальше он правится с Ctrl+Z."""
        if key in self.doc.data["clips"]:
            return
        try:
            self.doc.data["clips"][key] = anim_clip.load(Path(self.workspace.project) / key)
        except (OSError, ValueError) as error:
            self.workspace.error("anim.bad", error)

    def new(self):
        """Новый клип: сразу открыт и выбран у объекта."""
        if not self.workspace.project:
            return self.workspace.explain("assets.no_project")
        folder = Path(self.workspace.project) / "Animations"
        path = free_path(folder, str(tr("anim.name")), anim_clip.SUFFIX)
        try:
            folder.mkdir(exist_ok=True)
            write_file(path, anim_clip.empty())
        except OSError as error:
            return self.workspace.error("file.save_failed", error)
        key = path.relative_to(self.workspace.project).as_posix()
        item = self.panel.item
        if item:
            component_ops.add(self.doc, [item], "Animator")
            if not self.doc.data["scene"][item]["components"]["Animator"]["Idle"]:
                component_ops.write(self.doc, [item], "Animator", {"Idle": key})
        self.panel.open(key)

    def convert(self, key):
        """«Править» у .anim: движок переводит его в .pganim рядом (играет так же, кадр в кадр), ссылки сцен, префабов и
        контроллеров переходят на новый клип, и он открывается. Сам .anim остаётся как был — его можно удалить."""
        project = Path(self.workspace.project or "")
        source = project / key.split("#")[0]
        if not self.workspace.project or source.suffix.lower() != ".anim" or not source.is_file():
            return
        target = free_path(source.parent, source.stem, anim_clip.SUFFIX)
        try:
            done = subprocess.run(["dotnet", str(HOST), "--pganim", str(source), str(target)], capture_output=True, text=True, timeout=120)
        except (OSError, subprocess.TimeoutExpired) as error:
            return self.workspace.error("anim.convert_failed", error)
        if done.returncode != 0 or not target.is_file():
            return self.workspace.error("anim.convert_failed", done.stderr.strip()[-500:] or done.returncode)
        new = target.relative_to(project).as_posix()
        relink(self.doc, project, key, new)
        log.info("%s %s → %s", tr("anim.converted"), key, new)
        self.panel.open(new)
        return new

    def key_field(self, section, path, value):
        """В «Свойствах» над полем нажали I: запомнить его значение в этот момент времени."""
        target = anim_fields.target_of(section, path)
        item = self.doc.data["scene"].get(self.panel.item)
        field = anim_fields.find(self.doc, self.workspace.project, item, target[1]) if target and item and target[0] == "Field" else None
        if target and target[0] == "Field" and field is None:
            return self.window_says("anim.no_field")
        key = anim_fields.to_key(value, field)
        if not (target and item and key is not None):
            return self.window_says("anim.no_field")
        if self.own_clip(item):
            self.panel.edit.set_value(target, self.panel.time, key)
            self.panel.target = target
            self.panel.refresh()

    def own_clip(self, item, bones=False):
        """Свой клип, куда пишется ключ: открытый в окне; нет — .pganim из Idle объекта или новый.
        bones — ключ кости из «Сцены»: открыт .anim — не подменять его молча, а подсказать «Править»."""
        if self.panel.own:
            return self.panel.own
        if bones and self.panel.clip.lower().endswith(".anim"):
            return self.window_says("anim.read_only_unity")
        idle = item["components"].get("Animator", {}).get("Idle", "")
        if idle.endswith(anim_clip.SUFFIX):
            self.panel.open(idle)
        else:
            self.new()
        return self.panel.own

    @staticmethod
    def window_says(key):
        log.warning("%s", tr(key))

    def _ask(self, clip, model):
        path = Path(self.workspace.project or "") / model
        try:
            self.panel.shapes = glb.shapes(path) if model else []
        except (OSError, ValueError):
            self.panel.shapes = []
        if self.engine:
            self.engine.send(type="clip", name=clip, model=model)

    def _preview(self, item, clip, time):
        if self.engine:
            self.engine.flush()             # сначала правки сцены, потом поза
            self.engine.send(type="preview", id=item, clip=clip, time=time)
            self.viewport.refresh()

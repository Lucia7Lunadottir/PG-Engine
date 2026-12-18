"""Переименовали в «Проекте» скрипт с компонентом или граф «Логики» — компонент переименовывается везде
(core/component_rename.py), скрипты пересобираются: «Свойства» сразу знают новое имя."""
from pathlib import Path

from PyQt6.QtCore import QObject, QTimer

from ..core import component_rename
from ..core.logic import files as logic_files
from ..engine.logic_compiler import compile_to
from ..kit import tr
from ..core.log import log

GENERATED = "// Собрано из графа «Логика»"           # первая строка C#, собранного из графа: его можно убрать


class ComponentRenames(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        window.renames.moved_file.connect(self.moved)

    def moved(self, old_key, new_key):
        """old_key, new_key — пути от папки проекта (Renames.moved_file)."""
        project = self.window.workspace.project
        if not project or not (names := component_rename.names(Path(project) / old_key, Path(project) / new_key)):
            return
        old, new = names
        project = Path(project)
        if Path(new_key).suffix == ".cs":
            component_rename.rename_declaration(project / new_key, old, new)
        else:
            self._drop_old_code(project, old_key)
            compile_to(project, new_key, logic_files.load(project / new_key))      # новый C# — сразу, даже если граф закрыт
        doc = self.window.doc
        for section in ("scene", "logic", "clips"):
            items = doc.data[section]
            changes = {item_key: renamed for item_key, item in items.items() if (renamed := component_rename.renamed(item, old, new)) != item}
            if changes:
                doc.edit("component.renamed", section, changes)
        files = component_rename.rename_in_files(project, old, new, skip={Path(doc.path)} if doc.path else ())
        log.info(str(tr("component.renamed")).format(old, new, len(files)))
        if scripts := component_rename.mentions(project, old, skip={project / new_key}):
            log.warning(str(tr("component.renamed_in_scripts")).format(old, ", ".join(scripts)))
        QTimer.singleShot(0, self.window.play.build)          # новое имя — в «Свойства» после сборки

    def _drop_old_code(self, project, old_key):
        """Граф переименовали: его прежний C# (Scripts/Logic/Старое.cs) — долой, иначе компонентов стало бы два.
        Только наш, собранный из графа: свой скрипт с таким именем не трогаем."""
        old_code = logic_files.code_path(project, old_key)
        try:
            ours = old_code.read_text(encoding="utf-8").startswith(GENERATED)
        except OSError:
            return
        if ours:
            old_code.unlink()

"""Открыть скрипт: в UniPy Studio вместе с проектом (тогда есть подсказки), иначе — в программе по умолчанию."""
from pathlib import Path
import re
import shutil

from PyQt6.QtCore import QProcess, QUrl
from PyQt6.QtGui import QDesktopServices

from ..core import layout
from ..engine.scripts import write_project

PROGRAM = "unipy-studio"


def open_script(path, project, line=1):
    write_project(project)
    program = shutil.which(PROGRAM)
    if not (program and QProcess.startDetached(program, ["--project", str(layout.root(project)), "--file", str(path), "--line", str(line)])[0]):
        QDesktopServices.openUrl(QUrl.fromLocalFile(str(path)))


def find_component(project, name):
    """(файл, строка), где описан компонент, или None."""
    pattern = re.compile(rf"\bstruct\s+{re.escape(name)}\b")
    for path in sorted((Path(project) / "Scripts").rglob("*.cs")):
        for number, text in enumerate(path.read_text(encoding="utf-8", errors="replace").splitlines(), 1):
            if pattern.search(text):
                return path, number
    return None

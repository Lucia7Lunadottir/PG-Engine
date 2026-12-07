"""Открыть скрипт: в UniPy Studio вместе с проектом (тогда есть подсказки), иначе — в программе по умолчанию."""
import shutil

from PyQt6.QtCore import QProcess, QUrl
from PyQt6.QtGui import QDesktopServices

from ..engine.scripts import write_project

PROGRAM = "unipy-studio"


def open_script(path, project):
    write_project(project)
    program = shutil.which(PROGRAM)
    if not (program and QProcess.startDetached(program, ["--project", str(project), "--file", str(path)])[0]):
        QDesktopServices.openUrl(QUrl.fromLocalFile(str(path)))

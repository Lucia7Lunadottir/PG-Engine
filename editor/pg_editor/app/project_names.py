"""Имена файлов в «Проекте»: переименовать на месте и дать имя только что созданному файлу или папке.
Окно на C# показывает поле ввода; здесь — что считать хорошим именем и что делать, когда его дали."""
from pathlib import Path

from PyQt6.QtCore import QTimer

from ..core.free_name import free_path
from ..kit import tr


class ProjectNames:
    def __init__(self, link):
        """link — связка окна (ProjectLink): у неё папка проекта, выделение и сигналы."""
        self.link = link
        self.renaming = None                # какой файл окно должно начать переименовывать
        self.fresh = None                   # только что созданный файл, которому дают имя
        self.asked = 0                      # растёт, когда просят показать файл или дать ему имя: окно прокручивает к нему

    def start(self, path, fresh=False):
        """Попросить окно открыть поле имени у этого файла. fresh — файл только что создан: после имени покажем его настройки."""
        self.renaming = path
        self.fresh = path if fresh else None
        self.asked += 1
        self.link.changed.emit()

    def new_folder(self, where):
        """Новая папка: создать и сразу дать назвать. None — не вышло."""
        path = free_path(where, str(tr("folder.name")))
        try:
            path.mkdir()
        except OSError as error:
            self.link.failed.emit(str(error))
            return None
        self.link.rename(path)
        return path

    def apply(self, path, name):
        """Переименовать файл или папку. Расширение само не потеряется. Возвращает новый путь или None, если имя не годится."""
        new = name.strip()
        if not new or "/" in new or not path.exists():
            return None
        if path.is_file() and path.suffix and Path(new).suffix.lower() != path.suffix.lower():
            new += path.suffix
        target = path.with_name(new)
        if target == path or target.exists():
            return None
        try:
            path.rename(target)
        except OSError as error:
            self.link.failed.emit(str(error))
            return None
        if self.fresh == path:
            self.fresh = target
        link = self.link
        link.selection = [target if selected_path == path else selected_path for selected_path in link.selection]
        if path in link.opened:
            link.opened = (link.opened - {path}) | {target}
        link.renamed.emit(str(path.parent), path.name, target.name)
        link.settle.start()
        return target

    def done(self):
        """Поле имени закрыли (Enter, щелчок мимо или Esc). Файл был новым — теперь можно показать его настройки."""
        self.renaming = None
        if self.fresh:
            path, self.fresh = self.fresh, None
            QTimer.singleShot(0, lambda: (self.link.reveal(path), self.link.picked.emit(str(path))))
        self.link.changed.emit()

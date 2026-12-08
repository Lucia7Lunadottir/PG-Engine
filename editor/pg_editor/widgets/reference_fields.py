"""Поля-ссылки: объект сцены, файл, анимация. Выбрать в окне поиска или перетащить мышью."""
from html import escape
from pathlib import Path

from PyQt6.QtCore import QEvent, QFileInfo, QSize, Qt, pyqtSignal
from PyQt6.QtGui import QIcon
from PyQt6.QtWidgets import QHBoxLayout, QLabel, QPushButton, QSizePolicy, QToolButton, QWidget

from ..core import clips, schema, search
from ..core.mime import ENTITY, entity_ids
from ..kit import call, tr
from .component_icons import entity_icon
from .icons import set_icon
from .picker import ObjectPicker
from .thumbnails import MATERIALS, PICTURES, Thumbnails


class ReferenceEditor(QWidget):
    """Кнопка с названием, кружок поиска и крестик. Что можно выбрать, решает наследник."""
    edited = pyqtSignal(object)
    scope, kind = search.ASSET, "picker.kind_file"

    def __init__(self, field):
        super().__init__()
        self.field, self.context, self.value, self.picker = field, None, "", None
        row = QHBoxLayout(self)
        row.setContentsMargins(0, 0, 0, 0)
        row.setSpacing(0)
        self.button, find = QPushButton(), QToolButton()
        self.button.setObjectName("reference")
        self.button.setAcceptDrops(True)
        self.button.installEventFilter(self)
        self.button.setIconSize(QSize(15, 15))
        self.button.setMinimumWidth(40)
        self.button.setSizePolicy(QSizePolicy.Policy.Ignored, QSizePolicy.Policy.Fixed)
        find.setObjectName("referenceFind")
        set_icon(find, "target")
        call(find.setToolTip, tr("picker.title"))
        find.clicked.connect(lambda _=False: self.search())
        self.button.clicked.connect(lambda _=False: self.point())
        row.addWidget(self.button, 1)
        row.addWidget(find)

    def label(self):
        return QLabel(schema.label(self.field.name))

    def attach(self, context):
        self.context = context

    def set_value(self, value):
        self.value = value
        self.button.setIcon(QIcon())
        self.button.setText(self.title() if value else f"{tr('picker.none')} ({tr(self.kind)})")
        self.button.setProperty("empty", not value)
        self.button.style().polish(self.button)         # пустая ссылка — серая
        self.button.setToolTip(value)

    # --- отвечает наследник -------------------------------------------------------------
    def title(self):
        raise NotImplementedError

    def allows(self, found):
        """Можно ли выбрать это."""
        raise NotImplementedError

    def dropped(self, mime):
        """Что бросили: значение поля или None."""
        raise NotImplementedError

    # --- общее ------------------------------------------------------------------------------
    def point(self):
        """Щелчок по самой ссылке, как в Unity: показать, на что она указывает. Меняют её кружком справа или мышью."""
        show = getattr(self.context, "point_at", None)
        if self.value and show:
            show(self.scope, self.value)
        else:
            self.search()

    def search(self):
        if self.context:
            self.picker = ObjectPicker(self.window(), self.context, (self.scope,), self.allows, self.value)
            self.picker.chosen.connect(lambda found: self.edited.emit(found.key if found else ""))
            self.picker.show()

    def eventFilter(self, watched, event):
        if event.type() == QEvent.Type.KeyPress and event.key() in (Qt.Key.Key_Delete, Qt.Key.Key_Backspace):
            if self.value:
                self.edited.emit("")            # как в Unity: Delete очищает ссылку
            return True
        if event.type() == QEvent.Type.ShortcutOverride and event.key() == Qt.Key.Key_Delete:
            event.accept()                      # иначе Delete удалил бы объект сцены
            return True
        if event.type() in (QEvent.Type.DragEnter, QEvent.Type.DragMove, QEvent.Type.Drop) and self.context:
            value, outside = self.dropped(event.mimeData()), self.foreign(event.mimeData())
            event.setDropAction(Qt.DropAction.CopyAction)       # исходное остаётся на месте
            event.setAccepted(value is not None or outside is not None)
            if event.type() == QEvent.Type.Drop:
                value = self._bring(outside) if value is None and outside else value
                if value is not None:
                    self.edited.emit(value)
            return True
        return super().eventFilter(watched, event)

    def foreign(self, _mime):
        """Подходящий файл не из проекта: его скопируем к себе, как Unity. None — такого нет."""
        return None

    def _bring(self, path):
        assets = getattr(self.context, "assets", None)
        copy = assets.bring(path) if assets else None
        return Path(copy).resolve().relative_to(Path(self.context.project).resolve()).as_posix() if copy else None

    def file_from(self, mime):
        """Первый брошенный файл внутри проекта."""
        project = self.context.project
        for url in mime.urls() if project else ():
            path = Path(url.toLocalFile()).resolve()
            if path.is_relative_to(Path(project).resolve()):
                return path, path.relative_to(Path(project).resolve()).as_posix()
        return None, None


class EntityEditor(ReferenceEditor):
    """Другой объект сцены. options — какие компоненты у него должны быть."""
    scope, kind = search.SCENE, "picker.kind_entity"

    def title(self):
        entity = self.context.doc.data["scene"].get(self.value) if self.context else None
        if entity is None:
            return str(tr("picker.lost"))
        self.button.setIcon(entity_icon(entity))
        return entity["name"]

    def allows(self, found):
        return all(name in found.types for name in self.field.options)

    def dropped(self, mime):
        scene = self.context.doc.data["scene"]
        for item in entity_ids(mime) if mime.hasFormat(ENTITY) else ():
            if item in scene and not scene[item]["folder"] and all(n in scene[item]["components"] for n in self.field.options):
                return item
        return None


class FileEditor(ReferenceEditor):
    """Файл проекта. options — расширения. У картинок и материалов видно, что там."""
    SMALL, LARGE = QSize(15, 15), QSize(44, 44)

    def __init__(self, field):
        super().__init__(field)
        self.pictures = None
        if set(field.options) & (PICTURES | MATERIALS):
            self.pictures = Thumbnails(self)
            self.pictures.ready.connect(lambda _path: self.set_value(self.value))

    def set_value(self, value):
        super().set_value(value)
        path = Path(self.context.project) / value if value and self.pictures and self.context and self.context.project else None
        icon = self.pictures.icon(QFileInfo(str(path))) if path and path.is_file() else None
        self.button.setIconSize(self.LARGE if icon else self.SMALL)
        self.button.setProperty("large", bool(icon))
        self.button.style().polish(self.button)         # с картинкой поле выше
        if icon:
            self.button.setIcon(icon)
            if path.suffix[1:].lower() in PICTURES:
                self.button.setToolTip(f'<img src="{escape(path.as_uri())}" width="256"><br>{escape(value)}')

    def title(self):
        return Path(self.value).name

    def allows(self, found):
        return Path(found.key).suffix[1:].lower() in self.field.options and "#" not in found.key

    def dropped(self, mime):
        path, key = self.file_from(mime)
        return key if path and path.suffix[1:].lower() in self.field.options else None

    def foreign(self, mime):
        return next((Path(u.toLocalFile()) for u in mime.urls() if Path(u.toLocalFile()).is_file() and Path(u.toLocalFile()).suffix[1:].lower() in self.field.options), None) if self.context.project else None


class ClipEditor(ReferenceEditor):
    """Анимация: файл или клип внутри модели."""
    kind = "picker.kind_clip"

    def title(self):
        return clips.title(self.value)

    def allows(self, found):
        return "clip" in found.types

    def dropped(self, mime):
        path, _key = self.file_from(mime)
        found = clips.in_file(Path(self.context.project).resolve(), path) if path else []
        return found[0] if found else None

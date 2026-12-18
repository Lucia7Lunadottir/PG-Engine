"""Поля-ссылки: объект сцены, файл, анимация. Выбрать в окне поиска или перетащить мышью."""
from html import escape
from pathlib import Path

from PyQt6.QtCore import QEvent, QFileInfo, QSize, Qt, pyqtSignal
from PyQt6.QtGui import QIcon
from PyQt6.QtWidgets import QHBoxLayout, QLabel, QPushButton, QSizePolicy, QToolButton, QWidget

from ..core.anim import clips
from ..core import schema, search
from ..core.mime import ENTITY, entity_ids
from ..kit import call, tr
from .component_icons import entity_icon
from .icons import set_icon
from .picker import ObjectPicker
from .thumbnails import MATERIALS, PICTURES, Thumbnails


class ReferenceEditor(QWidget):
    """Кнопка с названием, кружок поиска и крестик. Что можно выбрать, решает наследник."""
    edited = pyqtSignal(object)
    scope = search.ASSET
    kind = "picker.kind_file"

    def __init__(self, field):
        super().__init__()
        self.field = field
        self.context = None
        self.value = ""
        self.picker = None
        row = QHBoxLayout(self)
        row.setContentsMargins(0, 0, 0, 0)
        row.setSpacing(0)
        self.button = QPushButton()
        find = QToolButton()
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
        """Подпись поля слева."""
        return QLabel(schema.label(self.field.name))

    def attach(self, context):
        """«Свойства» дают поле: документ (doc), папку проекта (project), как показать ссылку (point_at)."""
        self.context = context

    def set_value(self, value):
        """Показать ссылку: имя того, на что она указывает, или серое «Нет (файл)»."""
        self.value = value
        self.button.setIcon(QIcon())
        self.button.setText(self.title() if value else f"{tr('picker.none')} ({tr(self.kind)})")
        self.button.setProperty("empty", not value)
        self.button.style().polish(self.button)         # пустая ссылка — серая
        self.button.setToolTip(value)

    # --- отвечает наследник -------------------------------------------------------------
    def title(self):
        """Что написать на кнопке, когда ссылка не пустая."""
        raise NotImplementedError

    def allows(self, found):
        """Можно ли выбрать это."""
        raise NotImplementedError

    def dropped(self, mime):
        """Что бросили: значение поля или None."""
        raise NotImplementedError

    # --- общее ------------------------------------------------------------------------------
    def point(self):
        """Щелчок по самой ссылке: показать, на что она указывает. Меняют её кружком справа или мышью."""
        show = getattr(self.context, "point_at", None)
        if self.value and show:
            show(self.scope, self.value)
        else:
            self.search()

    def search(self):
        """Окно поиска (кружок справа): выбрали — edited с ключом, «Нет» — с пустой строкой."""
        if self.context:
            self.picker = ObjectPicker(self.window(), self.context, (self.scope,), self.allows, self.value)
            self.picker.chosen.connect(lambda found: self.edited.emit(found.key if found else ""))
            self.picker.show()

    def eventFilter(self, watched, event):
        """Клавиши и перетаскивание над кнопкой ссылки: Delete очищает, брошенный подходящий файл или объект — ставится.
        Фильтр событий — подсмотреть события кнопки, не делая свой класс кнопки (как RegisterCallback на чужой элемент)."""
        if event.type() == QEvent.Type.KeyPress and event.key() in (Qt.Key.Key_Delete, Qt.Key.Key_Backspace):
            if self.value:
                self.edited.emit("")            # Delete очищает ссылку
            return True
        if event.type() == QEvent.Type.ShortcutOverride and event.key() == Qt.Key.Key_Delete:
            event.accept()                      # иначе Delete удалил бы объект сцены
            return True
        if event.type() in (QEvent.Type.DragEnter, QEvent.Type.DragMove, QEvent.Type.Drop) and self.context:
            value = self.dropped(event.mimeData())
            outside = self.foreign(event.mimeData())
            event.setDropAction(Qt.DropAction.CopyAction)       # исходное остаётся на месте
            event.setAccepted(value is not None or outside is not None)
            if event.type() == QEvent.Type.Drop:
                value = self._bring(outside) if value is None and outside else value
                if value is not None:
                    self.edited.emit(value)
            return True
        return super().eventFilter(watched, event)

    def foreign(self, _mime):
        """Подходящий файл не из проекта: его скопируем к себе. None — такого нет."""
        return None

    def _bring(self, path):
        """Файл бросили снаружи проекта: скопировать в проект и вернуть его путь внутри проекта (или None)."""
        assets = getattr(self.context, "assets", None)
        copy = assets.bring(path) if assets else None
        if not copy:
            return None
        project = Path(self.context.project).resolve()
        return Path(copy).resolve().relative_to(project).as_posix()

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
    scope = search.SCENE
    kind = "picker.kind_entity"

    def title(self):
        """Имя объекта со значком; объект удалили — «потеряно»."""
        entity = self.context.doc.data["scene"].get(self.value) if self.context else None
        if entity is None:
            return str(tr("picker.lost"))
        self.button.setIcon(entity_icon(entity))
        return entity["name"]

    def allows(self, found):
        """В поиске — только объекты с нужными компонентами."""
        return all(name in found.types for name in self.field.options)

    def dropped(self, mime):
        """Объект, перетащенный из «Иерархии»: не папка и с нужными компонентами."""
        if not mime.hasFormat(ENTITY):
            return None
        scene = self.context.doc.data["scene"]
        for item in entity_ids(mime):
            if item not in scene or scene[item]["folder"]:
                continue
            if all(option in scene[item]["components"] for option in self.field.options):
                return item
        return None


class FileEditor(ReferenceEditor):
    """Файл проекта. options — расширения. У картинок и материалов видно, что там."""
    SMALL = QSize(15, 15)
    LARGE = QSize(44, 44)

    def __init__(self, field):
        super().__init__(field)
        self.pictures = None
        if set(field.options) & (PICTURES | MATERIALS):
            self.pictures = Thumbnails(self)
            self.pictures.ready.connect(lambda _path: self.set_value(self.value))

    def set_value(self, value):
        """Имя файла, а у картинки или материала — ещё и миниатюра (тогда поле выше, подсказка — картинкой)."""
        super().set_value(value)
        path = self._file(value)
        icon = self.pictures.icon(QFileInfo(str(path))) if path and path.is_file() else None
        self.button.setIconSize(self.LARGE if icon else self.SMALL)
        self.button.setProperty("large", bool(icon))
        self.button.style().polish(self.button)         # с картинкой поле выше
        if icon:
            self.button.setIcon(icon)
            if path.suffix[1:].lower() in PICTURES:
                self.button.setToolTip(f'<img src="{escape(path.as_uri())}" width="256"><br>{escape(value)}')

    def _file(self, value):
        """Полный путь файла, если для него нужна миниатюра и проект открыт; иначе None."""
        if not value or not self.pictures or not self.context or not self.context.project:
            return None
        return Path(self.context.project) / value

    def _fits(self, path):
        """Расширение файла — из разрешённых полем (options: ["png", "jpg"])."""
        return path.suffix[1:].lower() in self.field.options

    def title(self):
        """Имя файла без папок."""
        return Path(self.value).name

    def allows(self, found):
        """В поиске — файлы нужных расширений (не части внутри модели: у них в ключе «#»)."""
        return self._fits(Path(found.key)) and "#" not in found.key

    def dropped(self, mime):
        """Файл из «Проекта» нужного расширения."""
        path, key = self.file_from(mime)
        return key if path and self._fits(path) else None

    def foreign(self, mime):
        """Файл нужного расширения, брошенный из файлового менеджера (не из проекта): его скопируют к себе."""
        if not self.context.project:
            return None
        for url in mime.urls():
            path = Path(url.toLocalFile())
            if path.is_file() and self._fits(path):
                return path
        return None


class ClipEditor(ReferenceEditor):
    """Анимация: файл или клип внутри модели."""
    kind = "picker.kind_clip"

    def title(self):
        """Имя клипа (у клипа внутри модели — «модель: клип»)."""
        return clips.title(self.value)

    def allows(self, found):
        """В поиске — только клипы."""
        return "clip" in found.types

    def dropped(self, mime):
        """Брошенный файл с анимациями: первый клип в нём."""
        path, _key = self.file_from(mime)
        found = clips.in_file(Path(self.context.project).resolve(), path) if path else []
        return found[0] if found else None

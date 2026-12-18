"""Связка окна «Свойства» (оно на C#: engine/src/PG.Editor/Inspector) с редактором: какой раздел документа показан, какие
записи, закреплено ли, показан ли вместо записей скрипт или звук. Само окно спрашивает об этом командой inspected
(app/remote_inspector.py) и правит документ командами set, set_many, section_set.

Раньше это была панель на Qt (panels/inspector) — её нет с 15.12.2026; имя window.inspector и его поля остались прежними:
за них держатся команды окна, «Проект», сцена и расширения."""
from PyQt6.QtCore import QObject, pyqtSignal

from ..core import component_ops
from .inspector_edits import InspectorEdits
from .window_place import WindowPlace


class InspectorLink(QObject):
    code_wanted = pyqtSignal(str)
    script_wanted = pyqtSignal(str)     # открыть скрипт в редакторе кода
    layers_wanted = pyqtSignal()        # настроить слои и теги
    file_wanted = pyqtSignal(str)       # открыть настройки файла проекта
    tool_wanted = pyqtSignal(str, dict)  # взять инструмент сцены с этими значениями
    command_wanted = pyqtSignal(str, str)   # кнопка компонента: команда редактора и id объекта
    showing_changed = pyqtSignal()      # показывают другое: раздел, скрипт или звук

    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.section = "scene"              # какой раздел документа показан: scene, materials, models…
        self.ids = []                       # какие записи показаны (выделенные или закреплённые)
        self.project = None                 # папка проекта: полям-ссылкам, чтобы искать файлы
        self.point_at = None                # показать, на что указывает ссылка: (где искать, ключ)
        self.assets = None                  # чужую картинку, брошенную в поле, копирует в проект
        self.listen = None                  # послушать звук: ставит app/sound.py
        self.create_text = None             # завести ключ перевода из поля: ставит app/texts.py
        self.dialogs = None                 # над каким окном показывать диалоги (выбор файла высот): ставит главное окно
        self.locked = None                  # (раздел, [объекты]), если закрепили
        self.showing = ("section",)         # что показано: ("section",), ("script", путь), ("sound", путь, петля)
        self.edits = InspectorEdits(self)   # поле поменяли — записать в документ
        self.host = WindowPlace()           # место окна во вкладке «Свойства»
        doc.selected.connect(lambda section: section == self.section and self.refresh())
        doc.changed.connect(lambda section, _ids: section == self.section and self.refresh())
        doc.loaded.connect(self.refresh)
        self.refresh()

    @property
    def item_id(self):
        """Последний выделенный: его значения показаны в полях."""
        return self.ids[-1] if self.ids else None

    def refresh(self):
        """Какие записи показаны сейчас: выделенные или закреплённые — из тех, что ещё есть."""
        records = self.doc.data[self.section]
        wanted = self.locked[1] if self.locked else self.doc.selection[self.section]
        self.ids = [record_key for record_key in wanted if record_key in records]

    def show_section(self, section):
        """Показать раздел документа (щёлкнули в «Иерархии» — scene, в «Проекте» по материалу — materials)."""
        if self.locked:
            return
        self.section = section
        self.showing = ("section",)
        self.refresh()
        self.showing_changed.emit()

    def show_script(self, path):
        """Щёлкнули по скрипту в «Проекте»: показать код."""
        if self.locked:
            return
        self.ids = []
        self.showing = ("script", str(path))
        self.showing_changed.emit()

    def show_sound(self, path, loop):
        """Щёлкнули по звуку в «Проекте»: показать волну. False — «Свойства» закреплены."""
        if self.locked:
            return False
        self.ids = []
        self.showing = ("sound", str(path), list(loop))
        self.showing_changed.emit()
        return True

    def lock(self, on):
        """Закрепить «Свойства» на том, что показано сейчас (замок), или отпустить."""
        self.locked = (self.section, list(self.ids)) if on and self.ids else None
        self.refresh()
        self.showing_changed.emit()

    def add_component(self, name):
        """Добавить компонент всем выделенным (с тем, что ему нужно: component_needs.json)."""
        component_ops.add(self.doc, self.ids, name)

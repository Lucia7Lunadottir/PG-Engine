"""Расширения редактора на C#: собрать, запустить, выполнять их просьбы."""
from pathlib import Path

from PyQt6.QtCore import QObject, QSettings, QTimer
from PyQt6.QtWidgets import QMessageBox

from ..core import asset_kinds, schema
from ..engine import extensions
from ..kit import tr
from ..core.log import log
from ..core.free_name import free_path
from ..widgets.add_component import group_of
from .engine_watch import EngineWatch
from .extension_windows import ExtensionWindows
from .message_gate import MessageGate
from .remote_base import COMMANDS, RemoteError
from .remote_commands import RemoteCommands
from .window_place import WindowPlace

# нельзя посреди действия расширения: пусть сначала закончит
LATER = {"undo", "save", "play", "stop", "build"}
HUNG = 10000                    # мс: столько молчания считаем зависанием


class Extensions(QObject):
    def __init__(self, window):
        super().__init__(window)
        self.window = window
        self.doc = window.doc
        self.workspace = window.workspace
        self.process = None
        self.macro = False
        self.busy = 0
        self.gate = MessageGate()
        self.later = []
        self.mine = False
        self.windows = ExtensionWindows(window)
        self.engine_watch = EngineWatch(window)         # движок пересобрали — перезапустить и окна на C#, и «Сцену»
        window.play.engine_watch = self.engine_watch    # Play не начнётся на старом движке
        self.windows.said.connect(lambda message: self._say(**message))
        self.windows.menu_chosen.connect(self.run_menu)
        self.commands = RemoteCommands(window)
        self.builder = extensions.ExtensionBuilder()
        self.settings = QSettings("PG Engine", "Editor")
        self.builder.problem.connect(lambda bad, text: (log.error if bad else log.warning)(text))
        self.builder.built.connect(self._built)
        self.builder.failed.connect(lambda: log.error(str(tr("ext.failed"))))
        self.news, self.patience = QTimer(self), QTimer(self)
        self.pending = set()                # что сказать расширениям: "selection", "changed"
        for timer, time, slot in ((self.news, 120, self._tell_news), (self.patience, HUNG, lambda: log.warning(str(tr("ext.hung"))))):
            timer.setSingleShot(True)
            timer.setInterval(time)
            timer.timeout.connect(slot)
        self._listen(window)
        self.workspace.project_opened.connect(self._opened)
        window.play.builder.built.connect(self.build)
        window.play.builder.failed.connect(lambda: self._note("selection"))        # плашка «скрипты не собрались» в новых «Свойствах»
        window.play.builder.built.connect(lambda: self._note("selection"))

    def _listen(self, window):
        """О чём говорить окнам на C#: выделили другое ("selection") или что-то поменялось ("changed")."""
        self.doc.selected.connect(lambda section: section in ("scene", window.inspector.section) and self._note("selection"))
        # материалы правят прямо на объекте; остальные разделы — когда «Свойства» показывают их
        self.doc.changed.connect(lambda section, _ids: section in ("scene", "materials", window.inspector.section) and self._note("changed"))
        window.inspector.showing_changed.connect(lambda: self._note("selection"))
        window.console.changed.connect(lambda: self._note("changed"))          # новое сообщение — окну «Консоль»
        window.animation.changed.connect(lambda: self._note("changed"))        # клип, бегунок, выбранная дорожка — окну «Анимация»
        window.profiler.changed.connect(lambda: self._note("changed"))         # отчёт идущей игры — окну «Профайлер»
        window.mixer.changed.connect(lambda: self._note("changed"))            # группы и громкость сейчас — окну «Микшер»
        window.animator.changed.connect(lambda: self._note("changed"))         # контроллер, выбранное, что играет — окну «Аниматор»
        window.texts.changed.connect(lambda: self._note("changed"))            # таблицы переводов — окну «Языки»
        window.input.changed.connect(lambda: self._note("changed"))            # действия, выбранное, геймпады — окну «Управление»
        window.files.changed.connect(lambda: self._note("changed"))            # папка, файлы, выделение — окну «Проект»
        window.layers.changed.connect(lambda: self._note("changed"))           # слои и теги проекта — окну «Слои и теги»
        self.watch_graph(window.shader_page)
        self.watch_graph(window.vfx_page)
        window.settings_window.link.changed.connect(lambda: self._note("changed"))     # страница и настройки проекта — окну «Настройки»
        # страница интерфейса в режиме стилей: выделили другой элемент или поправили HTML
        window.ui_page.pages.model.picked.connect(lambda: getattr(window, "page_styles", False) and self._note("selection"))
        self.doc.changed.connect(lambda section, _ids: section == "pages" and getattr(window, "page_styles", False) and self._note("changed"))
        # звук для новых «Свойств»: его длина и картинка, где он сейчас играет
        window.sound.link.looked.connect(lambda answer: self.process and self._say(type="sound_look", answer=answer))
        window.sound.link.at.connect(lambda seconds: self.process and self._say(type="sound_at", at=seconds))

    def watch_graph(self, graph):
        """Узлы, провода, отметки отладчика поменялись — окну графа на C#. Граф «Логики» создаётся позже и зовёт это сам."""
        graph.changed.connect(lambda: self._note("changed"))
        graph.marked.connect(lambda: self._note("changed"))

    def note_changed(self):
        """Что-то, что показывают окна на C#, поменялось вне документа (ход сборки игры): пусть перечитают."""
        self._note("changed")

    def note_selection(self):
        """Окно справа стало показывать другое (например, стили элемента страницы): новым «Свойствам» перестроиться."""
        self._note("selection")

    @property
    def project(self):
        return Path(self.workspace.project) if self.workspace.project else None

    # --- собрать и запустить --------------------------------------------------------------
    def _opened(self, _folder):
        """Чужой код при открытии проекта не запускаем; свой, уже собранный здесь, — можно."""
        self.builder.stop()
        self.stop()
        mark = extensions.trust_mark(self.project) if extensions.has_extensions(self.project) else ""
        # встроенные окна («Свойства») работают всегда; расширения проекта — только свои, уже собранные здесь
        self.start(mine=bool(mark) and self.settings.value(f"extensions/{self.project}") == mark)

    def build(self):
        self.send_schema()                  # скрипты пересобрали: у компонентов могли появиться поля
        if self.project and extensions.has_extensions(self.project):
            self.builder.build(self.project)

    def _built(self):
        mark = extensions.trust_mark(self.project)
        if self.process and self.mine and self.settings.value(f"extensions/{self.project}") == mark:
            return                          # уже работает эта самая сборка
        self.settings.setValue(f"extensions/{self.project}", mark)
        self.start()

    def start(self, mine=True):
        self.stop()
        self.mine = mine
        self.process = extensions.ExtensionProcess(self.project, mine=mine)
        self.process.heard.connect(self._heard)
        self.process.ended.connect(self._ended)

    def stop(self):
        if self.process:
            process, self.process = self.process, None
            process.stop()
            process.deleteLater()
        self._finish_action(everything=True)
        self.windows.clear()

    def _ended(self, reason):
        """Окна на C# закрылись сами. «Консоль» — тоже окно на C#, поэтому причина видна и на месте самих окон."""
        log.error("%s\n%s", tr("ext.ended"), reason)
        self.stop()
        for place in self.window.findChildren(WindowPlace):
            place.explain(reason)

    def new(self):
        """Новое расширение с примером."""
        if not self.project:
            return self.workspace.explain("assets.no_project")
        try:
            extensions.write_project(self.project)
            path = free_path(self.project / "Editor", "MyWindow", ".cs")
            path = path.with_name(path.name.replace(" ", ""))
            path.write_text(extensions.TEMPLATE.format(name=path.stem), encoding="utf-8")
        except OSError as error:
            return self.workspace.error("file.save_failed", error)
        self.window.files.reveal(path)
        log.info("%s %s", tr("ext.made"), path.relative_to(self.project))

    # --- туда ----------------------------------------------------------------------------------
    def _say(self, **message):
        """Сказать процессу окон. Движения мыши, колесо и такты — не чаще, чем он успевает (app/message_gate.py)."""
        if self.process:
            for one in self.gate.take(message, self.busy):
                self._send(one)

    def _send(self, message):
        self.busy += 1
        self.patience.start()
        self.process.send(**message)

    def run_menu(self, path):
        if not self.process:
            raise RemoteError("extensions are not running: press Ctrl+B")
        self._say(type="menu", path=path)

    def _note(self, what):
        """Редактор меняет сцену десятки раз в секунду — расширениям хватит нескольких."""
        if self.process and self.windows.views:
            self.pending.add(what)
            if not self.news.isActive():
                self.news.start()

    def _tell_news(self):
        if self.busy:                       # изменил сам: скажем, когда закончит
            return self.news.start()
        for what in sorted(self.pending):
            self._say(type=what)
        self.pending.clear()

    # --- оттуда -----------------------------------------------------------------------------------
    def _heard(self, message):
        handler = {"hello": self._hello, "call": self._call, "draws": self.windows.update, "widgets": self.windows.update_widgets, "show": self.windows.show, "hide": lambda message: self.windows.close_dock(message["view"]),
                   "animate": lambda message: message["view"] in self.windows.views and self.windows.views[message["view"]].animate(message.get("on")),
                   "done": lambda _m: self._done(), "error": lambda message: log.error(message["text"]), "log": lambda message: log.info(message["text"])}.get(message.get("type"))
        if handler:
            handler(message)

    def _hello(self, message):
        """Процесс окон запустился: меню расширений, описание компонентов, встроенные окна."""
        self.windows.open(message)
        self.send_schema()
        self.windows.open_builtins()

    def send_schema(self):
        groups = {name: [group_of(name), str(tr(f"component.group_{group_of(name)}"))] for name in schema.COMPONENTS}
        assets = {kind: about["files"] for kind, about in asset_kinds.KINDS.items()}       # ассеты в событиях — выбор файла
        # готовые наборы значений ([ComponentPreset]): кнопки над полями компонента — «День», «Закат», «Ночь» у неба
        presets = {name: [[str(tr(f"ready.{key}")), values] for key, values in sets.items()] for name, sets in schema.COMPONENT_PRESETS.items()}
        self._say(type="schema", components=schema.plain(), groups=groups, calls=schema.CALLS, assets=assets, presets=presets)      # через _say: на всё, что сказали, процесс отвечает «готово»

    def _done(self):
        self.busy = max(0, self.busy - 1)
        if self.busy:
            return
        late = self.gate.idle() if self.process else []
        for message in late:                # освободился: последнее движение мыши, сложенные шаги колеса
            self._send(message)
        if not late:
            self.patience.stop()
            self._finish_action()

    # --- просьбы к редактору ---------------------------------------------------------------------------
    def _call(self, message):
        self.patience.start()               # жив, работает
        answer = {"type": "reply", "id": message["id"]}
        try:
            answer |= {"ok": True, "result": self._do(message["do"], message["with"])}
        except RemoteError as error:
            answer |= {"ok": False, "error": str(error)}
        except (KeyError, TypeError, ValueError) as error:
            answer |= {"ok": False, "error": repr(error)}
        if self.process:
            self.process.send(**answer)

    def _do(self, name, arguments):
        if name in ("message", "ask"):
            self._finish_action()           # пока человек думает, он должен видеть, что уже сделано
        if name == "message":
            return QMessageBox.information(self.window, "PG Engine", arguments["text"]) and None
        if name == "ask":
            return QMessageBox.question(self.window, "PG Engine", arguments["text"]) == QMessageBox.StandardButton.Yes
        if name in LATER:
            self.later.append((name, arguments))
            return None
        continued = name in ("set", "set_many", "set_material", "section_set") and arguments.get("merge")      # тянут ползунок: склеится с прошлой правкой, а пачка помешала бы
        if name in COMMANDS and not self.macro and not continued and getattr(COMMANDS[name], "edits", False):
            self.macro = True               # всё, что сделает это нажатие, отменится одним Ctrl+Z
            self.doc.undo.beginMacro("extension")
            self.doc.hold()
        return self.commands.run(name, arguments)

    def _finish_action(self, everything=False):
        if self.macro:
            self.macro = False
            self.doc.undo.endMacro()
            self.doc.release()
        if everything:
            self.busy = 0
            self.patience.stop()
            self.later.clear()
        later, self.later = self.later, []
        for name, arguments in later:
            try:
                self.commands.run(name, arguments)
            except RemoteError as error:
                log.error(str(error))

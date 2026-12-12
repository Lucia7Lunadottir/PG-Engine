import sys
import traceback

from PyQt6.QtWidgets import QApplication


def _report(kind, error, trace):
    """Ошибка в редакторе попадает в консоль, а не закрывает программу."""
    text = "".join(traceback.format_exception(kind, error, trace))
    sys.stderr.write(text)
    from ..panels.console.panel import log
    log.error(text)


def _data_ok():
    """Файлы data/*.json целы: иначе редактор упал бы при чтении узлов и компонентов без объяснения."""
    from ..core import data_check
    from ..kit import tr
    found = [str(tr(key)).format(**{**values, "hint": str(tr(values["hint"])) if values.get("hint") else values.get("raw", "")})
             for key, values in data_check.problems()]
    if found:
        from PyQt6.QtWidgets import QMessageBox
        text = str(tr("data_check.title")) + "\n\n" + "\n\n".join(found)
        sys.stderr.write(text + "\n")
        QMessageBox.critical(None, "PG Engine", text)
    return not found


def _choose(argv, theme=None):
    """Проект из командной строки, а без него — из лаунчера. (папка, создать ли) или (None, False), если закрыли."""
    if len(argv) > 1:
        return argv[1], False
    from ..launcher.window import Launcher
    launcher = Launcher(theme=theme)                # логотип в цвете темы, как заставка
    if launcher.exec() != Launcher.DialogCode.Accepted:
        return None, False
    return launcher.chosen, launcher.fresh


def _window(app, manager, splash):
    """Главное окно; открытый в нём проект поднимается наверх списка лаунчера."""
    splash.step(.62, "splash.editor")
    from ..engine.link import EngineLink
    from ..launcher.projects import ProjectList
    from .layout_keys import LayoutKeys
    from .main_window import MainWindow
    splash.step(.7, "splash.windows")
    app.layout_keys = LayoutKeys(app)
    app.installEventFilter(app.layout_keys)
    window = MainWindow(manager, EngineLink)
    splash.step(.8, "splash.project")
    window.workspace.project_opened.connect(lambda folder: ProjectList().touch(folder))
    return window


def run(argv):
    app = QApplication(argv)
    app.setApplicationName("pg-engine")
    app.setDesktopFileName("pg-engine")
    app.setStyle("Fusion")
    sys.excepthook = _report
    if not _data_ok():
        return 1
    from .. import kit
    kit.catalog.set_language(kit.catalog.lang, persist=False)
    from .splash import Splash, app_icon
    from .editor_theme import EditorThemes
    manager = EditorThemes(app, (kit.ROOT / "style.qss").read_text(encoding="utf-8"))      # тема персонажа, но фон не темнее Catppuccin Mocha
    app.setWindowIcon(app_icon(manager.theme))
    manager.on_change(lambda theme: app.setWindowIcon(app_icon(theme)))      # сменили тему персонажа — значок следом
    project, fresh = _choose(argv, manager.theme)
    if project is None:
        return 0                        # лаунчер закрыли: редактор не нужен
    splash = Splash(manager.theme)        # цвета заставки — из темы редактора
    splash.show()
    from . import engine_build
    trouble = ""
    if engine_build.needed():
        splash.step(.05, "splash.build")
        trouble = engine_build.build(splash, .05, .6)
    window = _window(app, manager, splash)
    (window.workspace.make_project(project, like_unity=True, template=fresh) if fresh else window.workspace.show_project(project))
    from ..panels.console.panel import log
    from .remote import Remote
    remote = Remote(window)
    remote.start()
    splash.step(.9, "splash.engine")
    splash.wait_for(window)
    if trouble:
        log.error("%s\n%s", kit.tr("engine.build_failed"), trouble)
    return app.exec()

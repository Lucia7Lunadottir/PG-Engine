import sys
import traceback

from PyQt6.QtWidgets import QApplication


def _report(kind, error, trace):
    """Ошибка в редакторе попадает в консоль, а не закрывает программу."""
    text = "".join(traceback.format_exception(kind, error, trace))
    sys.stderr.write(text)
    from ..panels.console.panel import log
    log.error(text)


def run(argv):
    app = QApplication(argv)
    app.setApplicationName("pg-engine")
    app.setDesktopFileName("pg-engine")
    app.setStyle("Fusion")
    sys.excepthook = _report
    from .. import kit
    kit.catalog.set_language(kit.catalog.lang, persist=False)
    from .splash import Splash, app_icon
    app.setWindowIcon(app_icon())
    splash = Splash()
    splash.show()
    from . import engine_build
    trouble = ""
    if engine_build.needed():
        splash.step(.05, "splash.build")
        trouble = engine_build.build(splash, .05, .6)
    splash.step(.62, "splash.editor")
    from ..engine.link import EngineLink
    from .layout_keys import LayoutKeys
    from .main_window import MainWindow
    from ..panels.console.panel import log
    from .remote import Remote
    splash.step(.7, "splash.windows")
    from .editor_theme import EditorThemes
    manager = EditorThemes(app, (kit.ROOT / "style.qss").read_text(encoding="utf-8"))      # тема персонажа, но фон не темнее Catppuccin Mocha
    layout_keys = LayoutKeys(app)
    app.installEventFilter(layout_keys)
    window = MainWindow(manager, EngineLink)
    if len(argv) > 1:
        splash.step(.8, "splash.project")
        window.workspace.show_project(argv[1])
    remote = Remote(window)
    remote.start()
    splash.step(.9, "splash.engine")
    splash.wait_for(window)
    if trouble:
        log.error("%s\n%s", kit.tr("engine.build_failed"), trouble)
    return app.exec()

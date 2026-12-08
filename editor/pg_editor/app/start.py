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
    from ..engine.link import EngineLink
    from .layout_keys import LayoutKeys
    from .main_window import MainWindow
    from .remote import Remote
    manager = kit.qt.ThemeManager(app, (kit.ROOT / "style.qss").read_text(encoding="utf-8"))
    kit.catalog.set_language(kit.catalog.lang, persist=False)
    layout_keys = LayoutKeys(app)
    app.installEventFilter(layout_keys)
    window = MainWindow(manager, EngineLink)
    if len(argv) > 1:
        window.workspace.show_project(argv[1])
    remote = Remote(window)
    remote.start()
    window.show()
    return app.exec()

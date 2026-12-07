from PyQt6.QtCore import QSize
from PyQt6.QtWidgets import QApplication

from test_engine import wait


def test_tiles_navigation_and_sort(win, tmp_path):
    for name in ("b", "a"):
        (tmp_path / name).mkdir()
    (tmp_path / "a" / "x.cs").write_text("")
    panel = win.files
    panel.set_root(tmp_path)
    assert panel.views.currentWidget() is panel.tiles and not panel.up.isEnabled()
    model = panel.model
    wait(lambda: model.rowCount(model.index(str(tmp_path))) == 2)
    panel._open(panel.tiles, model.index(str(tmp_path / "a")))
    assert panel.folder == tmp_path / "a" and panel.where.text().endswith("/ a") and panel.up.isEnabled()
    panel.up.click()
    assert panel.folder == tmp_path
    panel.enter(tmp_path.parent)                # выше проекта нельзя
    assert panel.folder == tmp_path
    panel.tiles_action.setChecked(False)
    assert panel.views.currentWidget() is panel.tree
    for i in range(panel.sort.count()):
        panel.sort.activated.emit(i)
    QApplication.processEvents()


def test_every_tool_has_icon_and_tooltip(win):
    for name, action in win.scene_page.buttons.items():
        assert not action.icon().pixmap(QSize(24, 24)).toImage().allGray() or not action.icon().isNull(), name
        assert "<b>" in action.toolTip() and f"({win.viewport.tools[name].shortcut})" in action.toolTip()

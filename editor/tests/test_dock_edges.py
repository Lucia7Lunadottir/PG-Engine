"""Её 20.12: «я не могу сделать Свойства снова полностью заполняющими всю вертикаль» — панель, отпущенная у правого края
окна, встаёт колонкой во всю высоту, у нижнего — строкой во всю ширину (app/dock_edges.py). Тащим мышью за заголовок,
как она."""
from PyQt6.QtCore import QMimeData, QPoint, QPointF, Qt
from PyQt6.QtGui import QDragMoveEvent, QDropEvent, QMouseEvent
from PyQt6.QtWidgets import QApplication, QWidget

from test_play import pause


def send(widget, kind, point, button, held):
    target = QWidget.mouseGrabber() or widget
    event = QMouseEvent(kind, QPointF(target.mapFromGlobal(point)), QPointF(point), button, held, Qt.KeyboardModifier.NoModifier)
    QApplication.sendEvent(target, event)


def drag(dock, target):
    """За заголовок панели — к точке экрана target, по шагам, как рукой."""
    title = dock.mapToGlobal(QPoint(40, 6))
    send(dock, QMouseEvent.Type.MouseButtonPress, title, Qt.MouseButton.LeftButton, Qt.MouseButton.LeftButton)
    for step in range(1, 31):
        send(dock, QMouseEvent.Type.MouseMove, title + (target - title) * step / 30, Qt.MouseButton.NoButton, Qt.MouseButton.LeftButton)
        pause(20)
    pause(300)
    send(dock, QMouseEvent.Type.MouseButtonRelease, target, Qt.MouseButton.LeftButton, Qt.MouseButton.NoButton)
    pause(400)


def test_panel_dropped_at_the_window_edge_fills_it(win):
    win.resize(1600, 900)
    win.show()
    pause(300)
    inspector = win.docks["inspector"]
    project = win.docks["project"]
    full_height = inspector.height()
    drag(inspector, project.mapToGlobal(QPoint(project.width() // 2, 4)))       # вынула «Свойства» в середину
    assert inspector.height() < full_height / 2
    drag(inspector, win.mapToGlobal(QPoint(win.width() - 10, win.height() // 2)))      # отпустила у правого края
    assert not inspector.isFloating() and inspector.height() >= full_height - 4
    assert inspector.geometry().right() >= win.width() - 4 and inspector.width() <= win.width() // 3 + 4
    assert project.geometry().right() < inspector.geometry().left()             # «Проект» — левее, а не под «Свойствами»
    before = inspector.geometry()
    point = inspector.mapToGlobal(QPoint(inspector.width() - 5, 6))
    send(inspector, QMouseEvent.Type.MouseButtonPress, point, Qt.MouseButton.LeftButton, Qt.MouseButton.LeftButton)
    send(inspector, QMouseEvent.Type.MouseButtonRelease, point, Qt.MouseButton.LeftButton, Qt.MouseButton.NoButton)
    pause(300)
    assert inspector.geometry() == before                                     # простой щелчок у края ничего не двигает
    hierarchy = win.docks["hierarchy"]
    drag(hierarchy, win.mapToGlobal(QPoint(win.width() // 3, win.height() - 10)))     # у нижнего края — строка во всю ширину
    assert not hierarchy.isFloating() and hierarchy.width() >= win.width() - 4


def test_wayland_drop_of_a_panel_at_the_edge(win):
    """Под Wayland Qt таскает панель как перетаскивание: окну приходят DragMove и Drop, отпускания кнопки нет.
    Придуманные события перетаскивания Qt не доставляет (нет настоящего перетаскивания) — даём их фильтру напрямую,
    в том виде, в каком Qt отдаёт их главному окну."""
    from pg_editor.app.dock_edges import DOCK_DRAG
    win.resize(1600, 900)
    win.show()
    pause(300)
    edges = win.dock_edges
    inspector = win.docks["inspector"]
    full_height = inspector.height()
    inspector.setFloating(True)                                                # вынула «Свойства»
    press = inspector.mapToGlobal(QPoint(10, 10))
    send(inspector, QMouseEvent.Type.MouseButtonPress, press, Qt.MouseButton.LeftButton, Qt.MouseButton.LeftButton)
    data = QMimeData()
    data.setData(DOCK_DRAG, b"")
    actions = Qt.DropAction.MoveAction
    middle = QPointF(win.width() / 2, win.height() / 2)
    edges.eventFilter(win, QDragMoveEvent(middle.toPoint(), actions, data, Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier))
    assert not edges.glow.isVisible()                                          # посередине — края не подсвечены
    edge = QPointF(win.width() - 10, win.height() / 2)
    edges.eventFilter(win, QDragMoveEvent(edge.toPoint(), actions, data, Qt.MouseButton.LeftButton, Qt.KeyboardModifier.NoModifier))
    glow = edges.glow.geometry()
    assert edges.glow.isVisible() and glow.height() > win.height() / 2 and glow.right() >= win.width() - 2     # подсвечен правый край
    edges.eventFilter(win, QDropEvent(edge, actions, data, Qt.MouseButton.NoButton, Qt.KeyboardModifier.NoModifier))
    pause(300)
    assert not edges.glow.isVisible()
    assert not inspector.isFloating() and inspector.height() >= full_height - 4 and inspector.geometry().right() >= win.width() - 4

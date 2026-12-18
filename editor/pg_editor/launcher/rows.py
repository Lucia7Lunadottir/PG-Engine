"""Строки проектов лаунчера, как в Equestria Unity (её 10.12: «лаунчер как Equestria Unity», «жаль, что не очень красиво»).

Одна строка — один проект: звёздочка (избранные — сверху), значок игры из её настроек или буква в цвете темы, название
и папка в две строки, когда открывали и «⋯». Строки рисует делегат, без виджета на каждую: список из сотни проектов
фильтруется и перерисовывается сразу."""
import time

from PyQt6.QtCore import QAbstractListModel, QModelIndex, QPointF, QRect, QRectF, QSize, Qt, pyqtSignal
from PyQt6.QtGui import QFont, QFontMetrics, QPainter, QPainterPath, QPixmap
from PyQt6.QtWidgets import QListView, QStyle, QStyledItemDelegate

from ..kit import qt, tr

PROJECT = Qt.ItemDataRole.UserRole
HEIGHT = 68
PAD = 14
AVATAR = 40
STAR = 28
MORE = 36


def ago(stamp, now=None):
    """«только что», «5 мин назад», «3 ч назад», «вчера» или дата."""
    if not stamp:
        return ""
    seconds = (now or time.time()) - stamp
    if seconds < 60:
        return str(tr("launcher.just_now"))
    if seconds < 3600:
        return str(tr("launcher.minutes_ago")).format(n=int(seconds // 60))
    if seconds < 86400:
        return str(tr("launcher.hours_ago")).format(n=int(seconds // 3600))
    if seconds < 2 * 86400:
        return str(tr("launcher.yesterday"))
    return time.strftime("%d.%m.%Y", time.localtime(stamp))


class ProjectRows(QAbstractListModel):
    def __init__(self):
        super().__init__()
        self.projects = []

    def show(self, projects):
        self.beginResetModel()
        self.projects = list(projects)
        self.endResetModel()

    def rowCount(self, parent=QModelIndex()):
        return 0 if parent.isValid() else len(self.projects)

    def data(self, index, role=Qt.ItemDataRole.DisplayRole):
        if not index.isValid():
            return None
        project = self.projects[index.row()]
        return project if role == PROJECT else project.name if role == Qt.ItemDataRole.DisplayRole else None


def parts(rect):
    """Где в строке звёздочка, значок, текст, время и «⋯»."""
    star = QRect(rect.left() + PAD, rect.center().y() - STAR // 2, STAR, STAR)
    avatar = QRect(star.right() + PAD, rect.center().y() - AVATAR // 2, AVATAR, AVATAR)
    more = QRect(rect.right() - PAD - MORE, rect.center().y() - MORE // 2, MORE, MORE)
    when = QRect(more.left() - 170, rect.top(), 160, rect.height())
    text = QRect(avatar.right() + PAD, rect.top(), when.left() - avatar.right() - 2 * PAD, rect.height())
    return star, avatar, text, when, more


class RowPainter(QStyledItemDelegate):
    def sizeHint(self, option, index):
        return QSize(option.rect.width(), HEIGHT)

    def paint(self, painter, option, index):
        project = index.data(PROJECT)
        rect = option.rect.adjusted(2, 3, -2, -3)
        base = QFont(option.font)
        painter.save()
        painter.setRenderHint(QPainter.RenderHint.Antialiasing)
        hover = option.state & QStyle.StateFlag.State_MouseOver
        chosen = option.state & QStyle.StateFlag.State_Selected
        painter.setPen(Qt.PenStyle.NoPen)
        painter.setBrush(qt.theme_color("accent", 60) if chosen else qt.theme_color("surface0", 200 if hover else 110))
        painter.drawRoundedRect(QRectF(rect), 10, 10)
        star, avatar, text, when, more = parts(rect)
        alpha = 255 if project.exists else 110
        painter.setPen(qt.theme_color("yellow" if project.starred else "surface2", alpha))
        painter.setFont(_font(base, 16))
        painter.drawText(star, Qt.AlignmentFlag.AlignCenter, "★" if project.starred else "☆")
        self._avatar(painter, avatar, project, alpha, base)
        self._text(painter, text, project, alpha, base)
        painter.setFont(base)
        painter.setPen(qt.theme_color("subtext", alpha))
        painter.drawText(when, Qt.AlignmentFlag.AlignVCenter | Qt.AlignmentFlag.AlignRight,
                   ago(project.opened) if project.exists else str(tr("launcher.missing")))
        if hover or chosen:
            painter.setPen(qt.theme_color("text"))
            painter.setFont(_font(base, 18))
            painter.drawText(more, Qt.AlignmentFlag.AlignCenter, "⋯")
        painter.restore()

    @staticmethod
    def _avatar(painter, box, project, alpha, base):
        """Значок игры (окно «Настройки» → Game → Icon), а нет его — первая буква в цвете темы."""
        clip = QPainterPath()
        clip.addRoundedRect(QRectF(box), 9, 9)
        picture = QPixmap(str(project.icon)) if project.icon else QPixmap()
        if not picture.isNull():
            painter.setClipPath(clip)
            painter.setOpacity(alpha / 255)
            painter.drawPixmap(box, picture.scaled(box.size(), Qt.AspectRatioMode.KeepAspectRatioByExpanding, Qt.TransformationMode.SmoothTransformation))
            painter.setOpacity(1)
            painter.setClipping(False)
            return
        painter.setPen(Qt.PenStyle.NoPen)
        painter.setBrush(qt.theme_color("accent", alpha))
        painter.drawPath(clip)
        painter.setPen(qt.theme_color("on_accent", alpha))
        painter.setFont(_font(base, 17, bold=True))
        painter.drawText(box, Qt.AlignmentFlag.AlignCenter, (project.name[:1] or "?").upper())

    @staticmethod
    def _text(painter, box, project, alpha, base):
        title = _font(base, base.pointSizeF() + 1.5, bold=True)
        path = QFont(base)
        half = box.height() // 2
        painter.setFont(title)
        painter.setPen(qt.theme_color("text", alpha))
        painter.drawText(box.adjusted(0, 0, 0, -half), Qt.AlignmentFlag.AlignLeft | Qt.AlignmentFlag.AlignBottom,
                   QFontMetrics(title).elidedText(project.name, Qt.TextElideMode.ElideRight, box.width()))
        painter.setFont(path)
        painter.setPen(qt.theme_color("subtext", alpha))
        painter.drawText(box.adjusted(0, half + 2, 0, 0), Qt.AlignmentFlag.AlignLeft | Qt.AlignmentFlag.AlignTop,
                   QFontMetrics(path).elidedText(str(project.path), Qt.TextElideMode.ElideMiddle, box.width()))


def _font(base, size, bold=False):
    font = QFont(base)
    if size:
        font.setPointSizeF(size)
    font.setBold(bold)
    return font


class ProjectView(QListView):
    """Список проектов: щелчок по звёздочке — в избранные, по «⋯» — меню, двойной — открыть."""
    starred = pyqtSignal(object)
    menu_wanted = pyqtSignal(object, QPointF)
    opened = pyqtSignal(object)

    def __init__(self):
        super().__init__()
        self.rows = ProjectRows()
        self.setModel(self.rows)
        self.setItemDelegate(RowPainter(self))
        self.setMouseTracking(True)
        self.setSpacing(2)
        self.setFrameShape(QListView.Shape.NoFrame)
        self.setVerticalScrollMode(QListView.ScrollMode.ScrollPerPixel)
        self.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
        self.customContextMenuRequested.connect(lambda at: self._menu_at(at))
        self.doubleClicked.connect(lambda index: self.opened.emit(index.data(PROJECT)))
        self.activated.connect(lambda index: self.opened.emit(index.data(PROJECT)))

    def current(self):
        index = self.currentIndex()
        return index.data(PROJECT) if index.isValid() else None

    def _menu_at(self, at):
        index = self.indexAt(at)
        if index.isValid():
            self.menu_wanted.emit(index.data(PROJECT), QPointF(self.viewport().mapToGlobal(at)))

    def mouseReleaseEvent(self, event):
        index = self.indexAt(event.position().toPoint())
        if index.isValid() and event.button() == Qt.MouseButton.LeftButton:
            star, _avatar, _text, _when, more = parts(self.visualRect(index).adjusted(2, 3, -2, -3))
            if star.contains(event.position().toPoint()):
                return self.starred.emit(index.data(PROJECT))
            if more.contains(event.position().toPoint()):
                self.setCurrentIndex(index)
                return self.menu_wanted.emit(index.data(PROJECT), QPointF(self.viewport().mapToGlobal(more.bottomLeft())))
        super().mouseReleaseEvent(event)

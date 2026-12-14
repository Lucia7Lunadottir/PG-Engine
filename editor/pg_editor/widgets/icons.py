"""Иконки в цветах темы: widgets/icons/*.svg рисуются линией, цвет подставляется здесь."""
from pathlib import Path
import weakref

from PyQt6 import sip
from PyQt6.QtCore import QByteArray, Qt
from PyQt6.QtGui import QIcon, QPainter, QPixmap
from PyQt6.QtSvg import QSvgRenderer

from ..kit import ROOT, qt

FOLDER = ROOT / "widgets/icons"
SIZE = 48                       # рисуем крупно, Qt уменьшит без потери чёткости
WRAP = ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="{color}" '
        'stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">{body}</svg>')


def _pixmap(name, color):
    body = (FOLDER / f"{name}.svg").read_text(encoding="utf-8").replace("currentColor", color)
    pixmap = QPixmap(SIZE, SIZE)
    pixmap.fill(Qt.GlobalColor.transparent)
    painter = QPainter(pixmap)
    QSvgRenderer(QByteArray(WRAP.format(color=color, body=body).encode())).render(painter)
    painter.end()
    return pixmap


def icon(name, role="text"):
    """role — цвет темы или «#rrggbb» для обычного состояния."""
    result = QIcon()
    for mode, state, role in ((QIcon.Mode.Normal, QIcon.State.Off, role), (QIcon.Mode.Normal, QIcon.State.On, "on_accent"),
                              (QIcon.Mode.Active, QIcon.State.On, "on_accent"), (QIcon.Mode.Disabled, QIcon.State.Off, "surface2")):
        result.addPixmap(_pixmap(name, role if role.startswith("#") else qt.theme_color(role).name()), mode, state)
    return result


def picture(name, role="text"):
    """Значок, который выглядит одинаково всегда: и в раскрытой строке дерева, и в выделенной."""
    return QIcon(_pixmap(name, role if role.startswith("#") else qt.theme_color(role).name()))


FILES = Path.home() / ".cache/pg-engine/icons"


def file(name, role="text"):
    """Значок файлом-картинкой в цвете темы — окнам на C# (они показывают картинки по пути). Рисуется один раз на цвет."""
    color = role if role.startswith("#") else qt.theme_color(role).name()
    path = FILES / f"{name}-{color.lstrip('#')}.png"
    if not path.exists():
        FILES.mkdir(parents=True, exist_ok=True)
        _pixmap(name, color).save(str(path))
    return str(path)


def on_theme(widget, act):
    """Сменили тему — act(widget). Подписка не держит виджет живым: закрытое окно не перерисовывается вместе с открытыми."""
    ref = weakref.ref(widget)

    def call(_theme):
        alive = ref()
        if alive is not None and not sip.isdeleted(alive):
            act(alive)
    qt.on_theme_change(call)


def set_icon(target, name):
    """Поставить иконку кнопке или действию; при смене темы она перекрасится."""
    target.setIcon(icon(name))
    ref = weakref.ref(target)

    def recolor(_theme):
        alive = ref()
        if alive is not None and not sip.isdeleted(alive):
            alive.setIcon(icon(name))
    qt.on_theme_change(recolor)

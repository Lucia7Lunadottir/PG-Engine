"""Окно Game: сколько кадров в секунду пришло от движка и сколько окно на самом деле нарисовало.

FPS в углу считает пришедшие кадры. Если окно рисует реже (система окон не даёт ему рисовать), на экране меньше, чем
в углу. Читать — pgctl game_frames: за последние SECONDS секунд. Самый долгий перерыв между кадрами — тоже: 60 кадров
в секунду могут прийти пачкой после секунды тишины, и в углу будет 60, а картинка встанет (её жалоба 23.12).
"""
import time
from collections import deque

from ..core.log import log

SECONDS = 3.0
NOTICED = 0.3           # перерыв дольше — записать в «Консоль» и журнал: её «секунда-две без картинки» (23.12)
FORGOTTEN = 10.0        # дольше — окно было спрятано или игра стояла, это не залипание
ALIKE = 2.0             # средняя разница уменьшенных кадров меньше (из 255) — та же картинка: зерно плёнки не считается


class FrameTruth:
    def __init__(self):
        self.arrived = deque()
        self.drawn = deque()
        self.picture = None             # отпечаток последней новой картинки
        self.picture_since = 0.0        # с какого времени картинка не меняется
        self.last_move = 0.0            # когда мышь последний раз двигалась над игрой

    def moved(self):
        """Мышь двигается над игрой: камера должна поворачиваться, картинка — меняться."""
        self.last_move = time.monotonic()

    def received(self, image=None):
        now = time.monotonic()
        self._add(self.arrived, "received", now)
        mouse_recently = now - self.last_move < FORGOTTEN
        if image is not None and mouse_recently:          # мышь стоит — не тратить на отпечатки ни доли кадра
            self._watch(fingerprint(image), now)

    def _watch(self, picture, now):
        """Кадры приходят, мышь двигается, а картинка та же — залипание из её жалобы 23.12 (FPS в углу меняется)."""
        if self.picture is None or difference(picture, self.picture) >= ALIKE:
            stood = now - self.picture_since
            if self.picture is not None and NOTICED < stood < FORGOTTEN and now - self.last_move < NOTICED:
                log.warning("game view: the same picture for %d ms while the mouse moved", round(stood * 1000))
            self.picture = picture
            self.picture_since = now

    def painted(self):
        self._add(self.drawn, "painted", time.monotonic())

    def _add(self, times, what, now):
        if times and NOTICED < now - times[-1] < FORGOTTEN:
            log.warning("game view: no frame %s for %d ms", what, round((now - times[-1]) * 1000))
        times.append(now)
        while times and now - times[0] > SECONDS:
            times.popleft()

    def report(self):
        now = time.monotonic()
        return {
            "received_per_second": per_second(self.arrived, now),
            "painted_per_second": per_second(self.drawn, now),
            "longest_wait_received_ms": longest_wait(self.arrived, now),
            "longest_wait_painted_ms": longest_wait(self.drawn, now),
        }


def per_second(times, now):
    """Сколько кадров в секунду за последние SECONDS секунд."""
    recent = sum(1 for moment in times if now - moment <= SECONDS)
    return round(recent / SECONDS, 1)


def longest_wait(times, now):
    """Самый долгий перерыв между соседними кадрами (и от последнего кадра до сейчас), миллисекунд."""
    longest = 0.0
    previous = None
    for moment in times:
        if previous is not None:
            longest = max(longest, moment - previous)
        previous = moment
    if previous is not None:
        longest = max(longest, now - previous)
    return round(longest * 1000)


def fingerprint(image):
    """Маленькая серая копия картинки 32×18: сглаженная, чтобы зерно плёнки и TAA-дрожание почти пропали."""
    from PyQt6.QtCore import Qt
    from PyQt6.QtGui import QImage
    small = image.scaled(32, 18, Qt.AspectRatioMode.IgnoreAspectRatio, Qt.TransformationMode.SmoothTransformation)
    gray = small.convertToFormat(QImage.Format.Format_Grayscale8)
    rows = []
    for row in range(gray.height()):
        line = gray.constScanLine(row)
        line.setsize(gray.width())
        rows.append(bytes(line))
    return b"".join(rows)


def difference(first, second):
    """Средняя разница двух отпечатков, 0..255."""
    if len(first) != len(second):
        return 255.0
    total = sum(abs(one - other) for one, other in zip(first, second))
    return total / len(first)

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


class FrameTruth:
    def __init__(self):
        self.arrived = deque()
        self.drawn = deque()

    def received(self):
        self._add(self.arrived, "received")

    def painted(self):
        self._add(self.drawn, "painted")

    def _add(self, times, what):
        now = time.monotonic()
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

"""Окно Game: сколько кадров в секунду пришло от движка и сколько окно на самом деле нарисовало.

FPS в углу считает пришедшие кадры. Если окно рисует реже (система окон не даёт ему рисовать), на экране меньше, чем
в углу. Читать — pgctl game_frames: за последние SECONDS секунд.
"""
import time
from collections import deque

SECONDS = 3.0


class FrameTruth:
    def __init__(self):
        self.arrived = deque()
        self.drawn = deque()

    def received(self):
        self._add(self.arrived)

    def painted(self):
        self._add(self.drawn)

    def _add(self, times):
        now = time.monotonic()
        times.append(now)
        while times and now - times[0] > SECONDS:
            times.popleft()

    def report(self):
        now = time.monotonic()
        per_second = lambda times: round(sum(1 for t in times if now - t <= SECONDS) / SECONDS, 1)      # noqa: E731
        return {"received_per_second": per_second(self.arrived), "painted_per_second": per_second(self.drawn)}

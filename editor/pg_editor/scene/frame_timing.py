"""Замер окна «Сцена»: сколько миллисекунд проходит от просьбы о кадре до готовой картинки.

«Сцена» просит кадр, только когда что-то поменялось (двинули камеру, правка), поэтому её FPS — это 1000 / это время,
пока камеру крутят. Профайлер движка этого не видит: он меряет только запущенную игру. Читать — pgctl scene_frames.
"""
import statistics
import time
from collections import deque

KEPT = 240


class FrameTiming:
    """Последние KEPT кадров: время от просьбы до кадра, в миллисекундах."""

    def __init__(self):
        self.times = deque(maxlen=KEPT)
        self.asked_at = None

    def asked(self):
        """Окно попросило кадр. Новая просьба до ответа заменяет старую: движок рисует последнюю."""
        if self.asked_at is None:
            self.asked_at = time.perf_counter()

    def arrived(self, drawn):
        """Кадр пришёл (drawn — с картинкой)."""
        if self.asked_at is None or not drawn:
            return
        self.times.append((time.perf_counter() - self.asked_at) * 1000)
        self.asked_at = None

    def report(self):
        """{frames, median_ms, worst_ms, fps}: fps — сколько кадров в секунду выйдет при таком времени, пока крутят камеру."""
        times = list(self.times)
        if not times:
            return {"frames": 0}
        median = statistics.median(times)
        return {"frames": len(times), "median_ms": round(median, 1), "worst_ms": round(max(times), 1),
                "fps": round(1000 / median, 1) if median > 0 else None}

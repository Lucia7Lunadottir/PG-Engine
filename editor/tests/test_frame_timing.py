"""Замер окна «Сцена» (pgctl scene_frames): время от просьбы о кадре до кадра."""
from pg_editor.scene.frame_timing import FrameTiming


def test_time_from_ask_to_frame():
    timing = FrameTiming()
    assert timing.report() == {"frames": 0}
    timing.asked()
    timing.asked()                      # вторая просьба до ответа не сбивает начало
    timing.arrived(True)
    timing.arrived(True)                # кадр без просьбы не считается
    timing.asked()
    timing.arrived(False)               # движок потерялся — не кадр
    report = timing.report()
    assert report["frames"] == 1
    assert report["median_ms"] >= 0

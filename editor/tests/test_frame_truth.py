"""pgctl game_frames: сколько кадров пришло и сколько окно нарисовало за 3 с, и самый долгий перерыв."""
from pg_editor.scene import frame_truth
from pg_editor.scene.frame_truth import FrameTruth


def test_counts_received_and_painted():
    truth = FrameTruth()
    for _ in range(9):
        truth.received()
    for _ in range(3):
        truth.painted()
    report = truth.report()
    assert report["received_per_second"] == 3.0
    assert report["painted_per_second"] == 1.0


def test_longest_wait_sees_a_pause_between_frames(monkeypatch):
    clock = iter([0.0, 0.016, 1.5, 1.516, 1.52])        # кадр, кадр, полторы секунды тишины, кадр, отчёт
    monkeypatch.setattr(frame_truth.time, "monotonic", lambda: next(clock))
    truth = FrameTruth()
    for _ in range(4):
        truth.received()
    report = truth.report()
    assert report["longest_wait_received_ms"] == 1484
    assert report["longest_wait_painted_ms"] == 0


def test_no_pause_when_frames_are_even(monkeypatch):
    clock = iter([0.0, 0.016, 0.032, 0.048, 0.05])
    monkeypatch.setattr(frame_truth.time, "monotonic", lambda: next(clock))
    truth = FrameTruth()
    for _ in range(4):
        truth.received()
    assert truth.report()["longest_wait_received_ms"] == 16


def test_a_long_pause_is_written_down(monkeypatch, caplog):
    clock = iter([0.0, 0.016, 1.5])
    monkeypatch.setattr(frame_truth.time, "monotonic", lambda: next(clock))
    truth = FrameTruth()
    with caplog.at_level("WARNING"):
        for _ in range(3):
            truth.received()
    assert "no frame received for 1484 ms" in caplog.text


def test_even_frames_write_nothing(monkeypatch, caplog):
    clock = iter([0.0, 0.016, 0.032])
    monkeypatch.setattr(frame_truth.time, "monotonic", lambda: next(clock))
    truth = FrameTruth()
    with caplog.at_level("WARNING"):
        for _ in range(3):
            truth.received()
    assert caplog.text == ""

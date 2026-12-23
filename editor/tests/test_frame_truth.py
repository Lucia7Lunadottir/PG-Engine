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


def test_a_standing_picture_while_the_mouse_moves_is_written_down(caplog):
    truth = FrameTruth()
    with caplog.at_level("WARNING"):
        truth._watch(bytes([10] * 8), 0.0)
        truth.last_move = 1.2
        truth._watch(bytes([11] * 8), 0.6)
        truth._watch(bytes([90] * 8), 1.3)
    assert "the same picture for 1300 ms while the mouse moved" in caplog.text


def test_a_standing_picture_without_the_mouse_writes_nothing(caplog):
    truth = FrameTruth()
    with caplog.at_level("WARNING"):
        truth._watch(bytes([10] * 8), 0.0)
        truth._watch(bytes([90] * 8), 1.3)
    assert caplog.text == ""


def test_fingerprint_tells_pictures_apart():
    from PyQt6.QtGui import QColor, QImage
    first = QImage(64, 36, QImage.Format.Format_RGB32)
    first.fill(QColor("red"))
    second = first.copy()
    assert frame_truth.difference(frame_truth.fingerprint(first), frame_truth.fingerprint(second)) == 0
    second.setPixelColor(3, 3, QColor("white"))         # одна точка зерна — та же картинка
    assert frame_truth.difference(frame_truth.fingerprint(first), frame_truth.fingerprint(second)) < frame_truth.ALIKE
    second.fill(QColor("blue"))
    assert frame_truth.difference(frame_truth.fingerprint(first), frame_truth.fingerprint(second)) >= frame_truth.ALIKE

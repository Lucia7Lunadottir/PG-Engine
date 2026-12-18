"""pgctl game_frames: сколько кадров пришло и сколько окно нарисовало за 3 с."""
from pg_editor.scene.frame_truth import FrameTruth


def test_counts_received_and_painted():
    truth = FrameTruth()
    for _ in range(9):
        truth.received()
    for _ in range(3):
        truth.painted()
    assert truth.report() == {"received_per_second": 3.0, "painted_per_second": 1.0}

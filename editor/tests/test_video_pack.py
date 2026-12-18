"""Ролики — в кадры при сборке (core/video_pack.py): в игре ffmpeg не нужен ни на Linux, ни на Windows (её решение 11.12)."""
import json
import struct
from pathlib import Path

from PyQt6.QtGui import QColor

from pg_editor.core import presets, video_pack
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot                      # noqa: F401
from test_video import ffmpeg, make, tone


@ffmpeg
def test_clip_becomes_frames_and_sound(tmp_path):
    make(tmp_path / "tv.mp4", .5)
    frames, sound = video_pack.pack(tmp_path / "tv.mp4", tmp_path / "cache")
    data = frames.read_bytes()
    assert data[:4] == b"PGV1"
    width, height, rate, count = struct.unpack("<iifi", data[4:20])
    assert (width, height) == (64, 48) and rate == 30 and 25 <= count <= 35          # 1 с по 30 кадров
    starts = struct.unpack(f"<{count + 1}q", data[20:20 + (count + 1) * 8])
    assert data[starts[0]:starts[0] + 2] == b"\xff\xd8" and starts[-1] == len(data)   # JPEG подряд, до конца файла
    assert sound and sound.read_bytes()[:4] == b"OggS"
    again = video_pack.pack(tmp_path / "tv.mp4", tmp_path / "cache")
    assert again == (frames, sound)                                                   # второй раз — из кэша
    converted = video_pack.convert([("Assets/tv.mp4", tmp_path / "tv.mp4"), ("Assets/a.png", tmp_path / "a.png")], tmp_path / "cache")
    assert [name for name, _p in converted] == ["Assets/tv.mp4.pgvideo", "Assets/tv.mp4.ogg", "Assets/a.png"]


def test_big_clip_is_scaled_like_the_engine():
    assert video_pack.size(1920, 1080) == (1280, 720) and video_pack.size(640, 480) == (640, 480)


@ffmpeg
@built
def test_game_plays_frames_without_the_clip(real, tmp_path):        # noqa: F811
    """Как у игрока: исходного .mp4 нет, только .pgvideo — телевизор всё равно красный, потом синий."""
    make(tmp_path / "src.mp4")
    frames, _sound = video_pack.pack(tmp_path / "src.mp4", tmp_path / "cache")
    (tmp_path / "src.mp4").unlink()
    (tmp_path / "tv.mp4.pgvideo").write_bytes(frames.read_bytes())
    (tmp_path / "Tv.pgmat").write_text(json.dumps({"Texture": "tv.mp4", "Style": "Unlit"}))
    real.project = str(tmp_path)
    cube = presets.make(real.doc, "cube")
    cube["components"]["Transform"].update(Position=[0, 1, 0], Scale=[3, 3, 3])
    cube["components"]["MeshRenderer"].update(Material="Tv.pgmat", Color="#ffffff")
    real.doc.reset({"scene": {"tv": cube}})
    seen = set()
    for _ in range(80):
        seen.add(tone(QColor(shoot(real, OrbitCamera(), 1).pixel(200, 150))))
        if {"red", "blue"} <= seen:
            break
    assert {"red", "blue"} <= seen, seen
    assert not Path(tmp_path / "tv.mp4").exists()

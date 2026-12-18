"""Видео: картинка материала (телевизор в сцене) и ролик на весь экран из кода. Разбирает его ffmpeg."""
import json
import shutil
import subprocess
from pathlib import Path

import pytest
from PyQt6.QtGui import QColor

from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from test_engine import built, real, shoot, wait                 # noqa: F401
from test_play import build, errors, game, pause, play           # noqa: F401

ffmpeg = pytest.mark.skipif(not shutil.which("ffmpeg"), reason="нет ffmpeg")


def make(path, seconds=.6):
    graph = f"color=red:s=64x48:r=30:d={seconds}[a];color=blue:s=64x48:r=30:d={seconds}[b];[a][b]concat=n=2:v=1[v]"
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "lavfi", "-i", f"sine=frequency=440:duration={2 * seconds}", "-filter_complex", graph,
                    "-map", "[v]", "-map", "0:a", "-c:v", "mpeg4", "-q:v", "2", "-c:a", "aac", str(path)], check=True, timeout=60)


def tone(color):
    return "red" if color.red() > color.blue() + 60 else "blue" if color.blue() > color.red() + 60 else None


@ffmpeg
@built
def test_video_is_a_picture_of_a_material(real, tmp_path):        # noqa: F811
    """Телевизор: у материала вместо картинки ролик — куб сначала красный, потом синий, и по кругу."""
    make(tmp_path / "tv.mp4")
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


@ffmpeg
@built
def test_video_play_from_code_covers_the_screen(game, tmp_path):     # noqa: F811
    win = game
    make(Path(win.workspace.project) / "intro.mp4", .8)
    scripts = Path(win.workspace.project) / "Scripts"
    scripts.mkdir(exist_ok=True)
    (scripts / "Intro.cs").write_text("""using PG;
public partial struct Intro : IComponent
{
    void Start() => Video.Play(new VideoLink("intro.mp4"));
}
""", encoding="utf-8")
    build(win)
    assert not errors(win), errors(win)
    from helpers import pony
    win.doc.select("scene", [pony(win)])
    win.inspector.add_component("Intro")
    seen = []
    play(win)
    win.play.session.frame.connect(lambda image: seen.append(tone(image.pixelColor(image.width() // 2, image.height() // 2))))
    wait(lambda: "blue" in seen, 15000)
    wait(lambda: seen[-1] is None, 15000)                         # ролик кончился — снова игра
    assert "red" in seen or seen.index("blue") > 0
    assert not errors(win), errors(win)


@ffmpeg
@built
def test_tv_sounds_from_its_place(game, tmp_path):     # noqa: F811
    """Её список 09.12: звук телевизора в сцене (3D). Ролик в Clip у AudioSource — движок достаёт его звук и играет от объекта."""
    import glob
    import os
    import tempfile
    win = game
    make(Path(win.workspace.project) / "tv.mp4", .8)
    (Path(win.workspace.project) / "Tv.pgmat").write_text(json.dumps({"Texture": "tv.mp4", "Style": "Unlit"}))
    tv = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", tv, ["components", "MeshRenderer", "Material"], "Tv.pgmat")
    from pg_editor.core import schema
    win.doc.patch("x", "scene", tv, ["components", "AudioSource"], {**schema.defaults(schema.COMPONENTS["AudioSource"]), "Clip": "tv.mp4", "Loop": True})
    before = set(glob.glob(os.path.join(tempfile.gettempdir(), "pg-video-*.wav")))
    play(win)
    wait(lambda: set(glob.glob(os.path.join(tempfile.gettempdir(), "pg-video-*.wav"))) - before, 15000)     # звук ролика достали
    pause(1000)
    assert not errors(win), errors(win)                          # «нет звука tv.mp4» не было

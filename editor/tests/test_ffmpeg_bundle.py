"""ffmpeg в собранную игру: какой файл можно класть, куда кладётся и что пишется в лицензии (core/ffmpeg_bundle.py)."""
import pytest

from pg_editor.core import build_settings as settings, ffmpeg_bundle
from pg_editor.engine import game_files

ELF, EXE = b"\x7fELF" + b"\0" * 60, b"MZ" + b"\0" * 60


def fake(tmp_path, head, config):
    path = tmp_path / "ffmpeg-file"
    path.write_bytes(head + b" configuration: --prefix=/x " + config + b" --enable-shared ")
    return path


@pytest.mark.parametrize("head, target, config, ok, kind", [
    (ELF, settings.LINUX, b"--enable-version3", True, "LGPL"),
    (ELF, settings.LINUX, b"--enable-gpl --enable-libx264", True, "GPL"),
    (ELF, settings.LINUX, b"--enable-gpl --enable-nonfree", False, "nonfree"),
    (EXE, settings.WINDOWS, b"", True, "LGPL"),
    (EXE, settings.LINUX, b"", False, "?"),                                 # .exe в игру для Linux — не тот файл
    (ELF, settings.WINDOWS, b"", False, "?"),
])
def test_check_reads_how_ffmpeg_was_built(tmp_path, head, target, config, ok, kind):
    verdict = ffmpeg_bundle.check(fake(tmp_path, head, config), target)
    assert (verdict.ok, verdict.license) == (ok, kind)


def test_packer_puts_ffmpeg_into_engine_and_licenses(tmp_path):
    source = fake(tmp_path, ELF, b"--enable-version3")
    (tmp_path / "out").mkdir()
    packer = game_files.Packer(tmp_path, "", tmp_path, {**settings.DEFAULTS, "ffmpeg": str(source)}, {}, None, tmp_path / "out", None)
    verdict = packer._ffmpeg()
    placed = tmp_path / "out/Engine/ffmpeg"
    assert verdict.license == "LGPL" and placed.read_bytes() == source.read_bytes() and placed.stat().st_mode & 0o111
    (tmp_path / "licenses.json").write_text('{"Stride": {"license": "MIT", "url": "https://stride3d.net"}}')
    game_files.licenses(tmp_path / "licenses.json", tmp_path / "out", verdict)
    text = (tmp_path / "out/Licenses.txt").read_text()
    assert "FFmpeg" in text and "LGPL" in text and "Stride" in text


def test_nonfree_stops_the_build(tmp_path):
    source = fake(tmp_path, ELF, b"--enable-gpl --enable-nonfree")
    packer = game_files.Packer(tmp_path, "", tmp_path, {**settings.DEFAULTS, "ffmpeg": str(source)}, {}, None, tmp_path / "out", None)
    with pytest.raises(ValueError, match="build.ffmpeg_nonfree"):
        packer._ffmpeg()

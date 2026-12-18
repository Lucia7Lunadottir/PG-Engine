"""Движок работает из своей копии сборки: сборку можно делать, пока редактор открыт (её просьба 10.12 — пересобираться самому)."""
import os

from pg_editor.engine import process, run_copy


def test_engine_runs_from_a_copy_that_a_new_build_does_not_touch(tmp_path, monkeypatch):
    build = tmp_path / "linux-x64"
    build.mkdir()
    host = build / "PG.EditorHost.dll"
    host.write_bytes(b"one")
    (build / "PG.Core.dll").write_bytes(b"one")
    monkeypatch.setattr(process, "HOST", host)
    first = run_copy.running(host)
    assert first != host and first.read_bytes() == b"one" and first.parent.name.startswith("run-")
    assert run_copy.running(host) == first                      # та же сборка — та же копия
    (build / "PG.Core.dll").write_bytes(b"two!")                 # сборка пишет поверх папки сборки…
    assert (first.parent / "PG.Core.dll").read_bytes() == b"one"   # …а копия работающего движка цела
    second = run_copy.running(host)
    assert second.parent != first.parent and (second.parent / "PG.Core.dll").read_bytes() == b"two!"
    for step in range(5):                                           # старые копии не копятся
        (build / "PG.Core.dll").write_bytes(b"x" * (step + 5))
        os.utime(build / "PG.Core.dll", ns=(step, step))
        run_copy.running(host)
    assert len(list(tmp_path.glob("run-*"))) == run_copy.KEEP


def test_anything_else_runs_as_it_is(tmp_path):
    other = tmp_path / "Other.dll"
    other.write_bytes(b"x")
    assert run_copy.running(other) == other

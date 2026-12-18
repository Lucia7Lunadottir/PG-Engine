"""Сторож лицензий: библиотека, которую не проверили, не попадёт в движок незаметно."""
import json
from pathlib import Path

from test_engine import built

ENGINE = Path(__file__).parents[2] / "engine"
FREE = {"MIT", "Apache-2.0", "Zlib", "BSD-2-Clause", "BSD-3-Clause", "Unlicense OR MIT"}
NEVER = ("SixLabors", "Friflo.Json")             # платная для крупных; LGPL


def known():
    return json.loads((ENGINE / "licenses.json").read_text(encoding="utf-8"))


@built
def test_only_checked_libraries_are_shipped():
    deps = json.loads((ENGINE / "src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.deps.json").read_text())
    shipped = {name.split("/")[0] for name, about in deps["libraries"].items() if about["type"] == "package"}
    assert not shipped - set(known()), "новая библиотека: проверь её лицензию и впиши в engine/licenses.json"
    assert not [text for text in shipped if text.startswith(NEVER)]


def test_every_license_is_free_for_games():
    assert not {key: value["license"] for key, value in known().items() if value["license"] not in FREE}

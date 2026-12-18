"""Её 16.12: в «Проекте» «очень не хватает иконок превью» — у моделей и префабов их не было. Их снимает движок
(Scene/ThumbnailMaker.cs); «Пересобрать превью» в меню стирает готовые и снимает заново."""
import json

from PyQt6.QtGui import QColor, QImage

from helpers import run
from test_resident import red_box
from test_engine import built, wait
from test_input import live                    # noqa: F401


def opaque_share(path):
    image = QImage(path)
    pixels = [(x, y) for x in range(0, image.width(), 4) for y in range(0, image.height(), 4)]
    return sum(QColor.fromRgba(image.pixel(x, y)).alpha() > 200 for x, y in pixels) / len(pixels), image


@built
def test_model_and_prefab_get_previews_and_rebuild(live, tmp_path):   # noqa: F811
    win = live
    project = win.files.root
    red_box(project / "Models" / "Box.gltf")
    (project / "Prefabs").mkdir(exist_ok=True)
    (project / "Prefabs" / "Two.pgprefab").write_text(json.dumps({"format": 1, "root": "a", "items": {
        "a": {"name": "A", "parent": None, "components": {"Transform": {"Position": [0, 0, 0]}, "MeshRenderer": {"Model": "Models/Box.gltf"}}},
        "b": {"name": "B", "parent": "a", "components": {"Transform": {"Position": [3, 0, 0]}, "MeshRenderer": {"Model": "Models/Box.gltf"}}}}}))
    thumbs = win.files.thumbs
    for path in (project / "Models" / "Box.gltf", project / "Prefabs" / "Two.pgprefab"):
        wait(lambda path=path: thumbs.of(path) is not None, 30000)
        share, image = opaque_share(thumbs.of(path))
        assert 0.05 < share < 0.95, (path.name, share)         # модель видна, вокруг — прозрачно
        corner = QColor.fromRgba(image.pixel(0, 0))
        assert corner.alpha() == 0
        centre = QColor.fromRgba(image.pixel(image.width() // 2, image.height() // 2))
        assert centre.red() > centre.blue() + 40, centre.name()  # красный куб
    before = thumbs.of(project / "Models" / "Box.gltf")
    run(win, "project_do", do="thumbs", path="Models/Box.gltf")
    wait(lambda: thumbs.of(project / "Models" / "Box.gltf") is not None, 30000)
    assert thumbs.of(project / "Models" / "Box.gltf") == before                # то же имя файла, снят заново

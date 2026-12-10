"""Файл переложили файловым менеджером, а не в редакторе: ссылки в сцене и в других файлах исправляются сами."""
import json
import shutil

from pg_editor.core import presets
from pg_editor.core.assets.asset_index import AssetIndex
from test_prefabs import project  # noqa: F401


def test_file_moved_with_its_passport(project, tmp_path):        # noqa: F811
    win = project
    (tmp_path / "Red.pgmat").write_text('{"Color": "#ff0000"}')
    (tmp_path / "Other.pgmat").write_text('{"Color": "#00ff00", "Texture": "Red.pgmat"}')       # ссылка в другом файле
    cube = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "Red.pgmat")
    win.renames.check()                                          # указатель запомнил, где что
    assert (tmp_path / "Red.pgmat.meta").exists()
    (tmp_path / "Materials").mkdir(exist_ok=True)
    shutil.move(tmp_path / "Red.pgmat", tmp_path / "Materials/Red.pgmat")          # как файловым менеджером: вместе с паспортом
    shutil.move(tmp_path / "Red.pgmat.meta", tmp_path / "Materials/Red.pgmat.meta")
    win.renames.check()
    assert win.doc.data["scene"][cube]["components"]["MeshRenderer"]["Material"] == "Materials/Red.pgmat"
    assert json.loads((tmp_path / "Other.pgmat").read_text())["Texture"] == "Materials/Red.pgmat"
    win.doc.undo.undo()                                          # исправление в сцене — обычная правка
    assert win.doc.data["scene"][cube]["components"]["MeshRenderer"]["Material"] == "Red.pgmat"


def test_file_moved_without_passport_is_found_by_name_and_size(project, tmp_path):     # noqa: F811
    win = project
    (tmp_path / "Glow.pgmat").write_text('{"Color": "#ffff00"}')
    cube = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], "Glow.pgmat")
    win.renames.check()
    guid = json.loads((tmp_path / "Glow.pgmat.meta").read_text())["guid"]
    (tmp_path / "Deep").mkdir()
    shutil.move(tmp_path / "Glow.pgmat", tmp_path / "Deep/Glow.pgmat")             # паспорт остался на старом месте
    (tmp_path / "Glow.pgmat.meta").unlink()
    win.renames.check()
    assert win.doc.data["scene"][cube]["components"]["MeshRenderer"]["Material"] == "Deep/Glow.pgmat"
    assert json.loads((tmp_path / "Deep/Glow.pgmat.meta").read_text())["guid"] == guid           # тот же номер


def test_nothing_moved_nothing_changes(tmp_path):
    (tmp_path / "A.pgmat").write_text("{}")
    index = AssetIndex(tmp_path)
    assert index.moves() == [] and index.moves() == []


def test_baked_light_and_navigation_have_passports_too(project, tmp_path):     # noqa: F811
    """Её вопрос 10.12 «id всех ассетов?»: запечённый свет, навигация, страницы, видео, шрифты, исходные модели — тоже с номером."""
    win = project
    (tmp_path / "Lighting").mkdir(exist_ok=True)
    (tmp_path / "Lighting/Main.pglight").write_bytes(b"light")
    probes = presets.create(win.doc, "light_probes")
    win.doc.patch("x", "scene", probes, ["components", "LightProbes", "Baked"], "Lighting/Main.pglight")
    for name in ("Navigation.pgnav", "main.html", "Intro.mp4", "Font.ttf", "Pony.fbx", "Cut.pgtimeline"):
        (tmp_path / name).write_bytes(b"x" + name.encode())
    win.renames.check()
    for name in ("Lighting/Main.pglight", "Navigation.pgnav", "main.html", "Intro.mp4", "Font.ttf", "Pony.fbx", "Cut.pgtimeline"):
        assert (tmp_path / f"{name}.meta").exists(), name
    (tmp_path / "Baked").mkdir()
    shutil.move(tmp_path / "Lighting/Main.pglight", tmp_path / "Baked/Main.pglight")
    shutil.move(tmp_path / "Lighting/Main.pglight.meta", tmp_path / "Baked/Main.pglight.meta")
    win.renames.check()
    assert win.doc.data["scene"][probes]["components"]["LightProbes"]["Baked"] == "Baked/Main.pglight"

"""Свои панели (.pgpanel), паспорта файлов и переименования."""
import json

import pytest
from PyQt6.QtWidgets import QPushButton

from pg_editor.core.assets import asset_meta, model_import, panel_file
from test_play import errors, game                               # noqa: F401
from test_tools import place


def panel(win, path):
    return win.panels.docks[path].widget()


def test_template_is_correct():
    assert panel_file.parse(panel_file.TEMPLATE).values["title"] == "Моя панель"


@pytest.mark.parametrize("text,word", [("<Panel", "строка"), ("<Row/>", "Panel"), ("<Panel><Knopka/></Panel>", "Knopka"), ("", "строка"),
                                       ("<Panel><Button text='a'/></Panel>", "run"), ("<Panel><Label text='a' size='3'/></Panel>", "size")])
def test_mistakes_are_explained(text, word):
    with pytest.raises(panel_file.PanelError, match=word):
        panel_file.parse(text)


def test_commands_text():
    assert panel_file.commands("create preset=cube position=[1,2,3]; play", []) == [("create", {"preset": "cube", "position": [1, 2, 3]}), ("play", {})]
    assert panel_file.commands("rename id=$selected name='Два слова'", ["a", "b"]) == [("rename", {"id": "b", "name": "Два слова"})]
    assert [values["id"] for _n, values in panel_file.commands("delete id=$each", ["a", "b"])] == ["a", "b"]
    for bad in ("delete id=$selected", "create cube", "create 'x"):
        with pytest.raises(panel_file.PanelError):
            panel_file.commands(bad, [])


def test_new_panel_works_at_once(game, tmp_path):                # noqa: F811
    win = game
    win.panels.new()
    path = tmp_path / "Editor/Моя панель.pgpanel"
    assert path.exists()
    count = len(win.doc.data["scene"])
    next(event for event in panel(win, path).findChildren(QPushButton) if event.text() == "Куб").click()
    assert len(win.doc.data["scene"]) == count + 1
    cube = win.doc.selection["scene"][0]
    editor = next(field_editor for component, field_editor, _l in panel(win, path).bound if component == "Transform")
    editor.edited.emit([5, 6, 7])
    assert win.doc.data["scene"][cube]["components"]["Transform"]["Position"] == [5, 6, 7]
    assert next(line for component, _e, line in panel(win, path).bound if component == "Light").isHidden()      # у куба лампы нет
    next(event for event in panel(win, path).findChildren(QPushButton) if "ноль" in event.text()).click()
    assert win.doc.data["scene"][cube]["components"]["Transform"]["Position"] == [0, 0, 0]
    win.doc.undo.undo()
    assert win.doc.data["scene"][cube]["components"]["Transform"]["Position"] == [5, 6, 7]
    path.write_text("<Panel title='Другая'><Label text='привет'/></Panel>")
    win.panels.reload()
    assert win.panels.docks[path].windowTitle() == "Другая" and not panel(win, path).findChildren(QPushButton)
    path.write_text("<Panel><Ой/></Panel>")
    win.panels.reload()
    path.unlink()
    win.panels.reload()
    assert path not in win.panels.docks


def test_wrong_button_is_explained_not_crashed(game):            # noqa: F811
    for text in ("no_such_command", "create preset=nope", "set id=$selected component=A field=B value=1", "create"):
        game.doc.select("scene", [])
        game.panels.run(text)
    assert len(errors(game)) == 4


def test_meta_keeps_its_number(tmp_path):
    asset = tmp_path / "a.glb"
    first = asset_meta.write(asset, **{"import": {"Scale": 2}})
    second = asset_meta.write(asset, contents={})
    assert first["guid"] == second["guid"] and second["import"] == {"Scale": 2}
    asset_meta.path_of(asset).write_text("мусор")
    assert asset_meta.read(asset) == {}


def test_old_settings_file_still_works(tmp_path):
    (tmp_path / "a.glb.pgmodel").write_text(json.dumps({"Scale": 3}))
    assert model_import.read_settings(tmp_path / "a.glb")["Scale"] == 3


def test_relink_understands_folders_and_clips():
    data = {"a": "Models/Pony.glb", "b": ["Models/Pony.glb#Walk", "Models/Pony.glb2"], "c": {"x": "Models"}}
    assert asset_meta.relinked(data, "Models/Pony.glb", "M/New.glb") == {"a": "M/New.glb", "b": ["M/New.glb#Walk", "Models/Pony.glb2"], "c": {"x": "Models"}}
    assert asset_meta.relinked("Models/Pony.glb", "Models", "Art") == "Art/Pony.glb"


def test_rename_in_project_fixes_everything(game, tmp_path):     # noqa: F811
    win = game
    (tmp_path / "Materials").mkdir(exist_ok=True)
    old, new = tmp_path / "Materials/Red.pgmat", tmp_path / "Materials/Blue.pgmat"
    win.assets.files.create(old)
    asset_meta.write(old)
    key = win.assets.files.open(win.doc, old)
    cube = place(win, "cube", 0, 0, 0)
    win.doc.patch("x", "scene", cube, ["components", "MeshRenderer", "Material"], key)
    other = tmp_path / "Scenes/Other.pgscene"
    other.write_text(json.dumps({"scene": {"a": {"components": {"MeshRenderer": {"Material": key}}}}}))
    old.rename(new)
    win.files.renamed.emit(str(tmp_path / "Materials"), "Red.pgmat", "Blue.pgmat")
    assert win.doc.data["scene"][cube]["components"]["MeshRenderer"]["Material"] == "Materials/Blue.pgmat"
    assert "Materials/Blue.pgmat" in win.doc.data["materials"] and key not in win.doc.data["materials"]
    assert "Materials/Blue.pgmat" in other.read_text() and asset_meta.path_of(new).exists()


def test_service_files_are_hidden_in_project(game, tmp_path):    # noqa: F811
    from test_engine import wait
    win, folder = game, tmp_path / "Textures"
    (folder / "a.png").write_bytes(b"")
    (folder / "a.png.meta").write_text("{}")
    win.files.enter(folder)
    assert [file["full"] for file in win.files.state()["files"]] == ["a.png"]       # паспорт нужен движку, а не глазам

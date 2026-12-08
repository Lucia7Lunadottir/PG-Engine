"""Расширения редактора на C#: от файла до кнопки."""
import pytest
from PyQt6.QtWidgets import QPushButton

from helpers import pony
from pg_editor.engine import extensions as ext
from pg_editor.panels.extensions.view import ExtensionView
from test_engine import built, wait
from test_play import errors, game, pause                        # noqa: F401

CODE = """
public class Planter : EditorWindow
{
    [MenuItem("Мои/Сад/Посадить", "Ctrl+Alt+P")] static void Open() => GetWindow<Planter>("Сад");
    [MenuItem("Мои/Сломать")] static void Crash() => throw new InvalidOperationException("ой-ой");
    [MenuItem("Мои/Закрыть")] static void Shut() => GetWindow<Planter>().Close();

    public override void CreateGUI()
    {
        var count = new SliderInt("Сколько", 1, 20) { value = 3 };
        var info = new Label("пусто");
        var plant = new Button { text = "Посадить" };
        plant.clicked += () =>
        {
            for (int i = 0; i < count.value; i++)
            {
                var tree = Scene.Create("tree", $"Дерево {i}", new Vector3(i * 2, 0, 0));
                tree.Scale = new Vector3(2, 2, 2);
                tree.AddComponent("RigidBody");
                tree.Set("RigidBody", "Mass", 7.5f);
            }
            info.text = $"деревьев {Scene.All.Count(o => o.Name.StartsWith("Дерево"))}";
            Console.WriteLine("посадила");
        };
        var mass = new FloatField("Масса");
        rootVisualElement.Add(count);
        rootVisualElement.Add(plant);
        rootVisualElement.Add(info);
        Selection.selectionChanged += () => info.text = Selection.Active?.Name ?? "ничего";
    }
}

[CustomEditor("Light")]
public class LightTools : ComponentEditor
{
    public override VisualElement CreateInspectorGUI()
    {
        var box = new VisualElement();
        var power = new Slider("Сила", 0, 50);
        power.BindProperty(target, "Light", "Intensity");
        var button = new Button { text = "Вдвое ярче" };
        button.clicked += () => target.Set("Light", "Intensity", target.GetFloat("Light", "Intensity") * 2);
        box.Add(power);
        box.Add(button);
        return box;
    }
}
"""


@pytest.fixture
def garden(game, tmp_path):                                      # noqa: F811
    (tmp_path / "Editor").mkdir()
    (tmp_path / "Editor/Planter.cs").write_text(CODE)
    game.play.build()
    wait(lambda: game.extensions.windows.editors or errors(game), 60000)
    assert not errors(game), errors(game)
    yield game
    game.extensions.stop()


def open_window(win):
    win.extensions.run_menu("Мои/Сад/Посадить")
    wait(lambda: win.extensions.windows.docks and button(win, "Посадить") is not None)


def button(where, text):
    return next((b for v in where.findChildren(ExtensionView) for b in v.findChildren(QPushButton) if b.text() == text), None)


def trees(win):
    return [e for e in win.doc.data["scene"].values() if e["name"].startswith("Дерево")]


def idle(win):
    wait(lambda: not win.extensions.busy)


@built
def test_menu_window_button_and_single_undo(garden):
    win = garden
    assert [m.title() for m in win.extensions.windows.menus] == ["Мои", "Сад"]
    open_window(win)
    assert win.extensions.windows.docks["window:Planter"].windowTitle() == "Сад"
    before = win.doc.undo.count()
    button(win, "Посадить").click()
    wait(lambda: len(trees(win)) == 3)
    idle(win)
    assert all(t["components"]["RigidBody"]["Mass"] == 7.5 and t["components"]["Transform"]["Scale"] == [2, 2, 2] for t in trees(win))
    assert win.doc.undo.count() == before + 1
    win.doc.undo.undo()                                          # один Ctrl+Z — и сада нет
    assert trees(win) == []
    assert ("INFO", "посадила") in win.lines


@built
def test_slider_and_selection_events(garden):
    win = garden
    open_window(win)
    view = win.extensions.windows.views["window:Planter"]
    slider = next(p.editor for p in view.parts.values() if hasattr(p, "editor"))
    slider.box.setValue(5)
    idle(win)
    button(win, "Посадить").click()
    wait(lambda: len(trees(win)) == 5)
    idle(win)
    win.doc.select("scene", [pony(win)])
    wait(lambda: any(getattr(p, "text", str)() == "Pony" for p in view.parts.values()))


@built
def test_crash_is_explained_and_everything_lives(garden):
    win = garden
    win.extensions.run_menu("Мои/Сломать")
    wait(lambda: errors(win))
    assert "ой-ой" in errors(win)[0] and "Planter.cs" in errors(win)[0]
    open_window(win)
    win.extensions.windows.docks["window:Planter"].close()               # закрыл человек
    wait(lambda: not win.extensions.windows.docks)
    open_window(win)
    win.extensions.run_menu("Мои/Закрыть")                       # закрыл сам код
    wait(lambda: not win.extensions.windows.docks)


@built
def test_component_editor_in_inspector(garden):
    from pg_editor.core import presets
    win = garden
    lamp = presets.create(win.doc, "lamp")
    wait(lambda: button(win.inspector, "Вдвое ярче") is not None)
    intensity = lambda: win.doc.data["scene"][lamp]["components"]["Light"]["Intensity"]         # noqa: E731
    start = intensity()
    button(win.inspector, "Вдвое ярче").click()
    wait(lambda: intensity() == start * 2)
    slider = lambda: next(p.editor for v in win.inspector.findChildren(ExtensionView) for p in v.parts.values() if hasattr(p, "editor"))     # noqa: E731
    wait(lambda: abs(slider().box.value() - start * 2) < .01)    # связанное поле узнало само
    slider().box.setValue(9)
    wait(lambda: intensity() == 9)
    idle(win)
    win.doc.delete("x", "scene", [lamp])
    pause(400)
    assert not errors(win), errors(win)


@built
def test_code_is_not_run_until_the_person_builds_it(game, tmp_path):     # noqa: F811
    (tmp_path / "Editor").mkdir()
    (tmp_path / "Editor/Planter.cs").write_text(CODE)
    game.workspace.show_project(tmp_path)
    assert game.extensions.process is None
    game.play.build()
    wait(lambda: game.extensions.windows.editors, 60000)
    game.workspace.show_project(tmp_path)                        # своё, собранное здесь — запускается само
    wait(lambda: game.extensions.windows.editors)
    game.extensions.stop()
    (tmp_path / "Editor/Planter.cs").write_text(CODE + "// изменили без меня")
    game.workspace.show_project(tmp_path)
    assert game.extensions.process is None


@built
def test_compile_error_names_the_line(game, tmp_path):           # noqa: F811
    (tmp_path / "Editor").mkdir()
    (tmp_path / "Editor/Bad.cs").write_text("public class Bad : EditorWindow\n{\n    public override void CreateGUI() => rootVisualElement.Ad();\n}\n")
    game.play.build()
    wait(lambda: errors(game), 60000)
    assert errors(game)[0].startswith("Editor/Bad.cs:3 ")
    wait(lambda: not game.extensions.builder.busy)


@built
def test_example_from_menu_works(game, tmp_path):                # noqa: F811
    game.extensions.new()
    assert (tmp_path / "Editor/MyWindow.cs").exists()
    game.play.build()
    wait(lambda: game.extensions.windows.menus or errors(game), 60000)
    assert not errors(game), errors(game)
    game.extensions.run_menu("Мои/MyWindow")
    wait(lambda: button(game, "Поставить кубы в ряд") is not None)
    before = len(game.doc.data["scene"])
    button(game, "Поставить кубы в ряд").click()
    wait(lambda: len(game.doc.data["scene"]) == before + 5)
    idle(game)
    game.extensions.stop()


def test_dead_process_leaves_editor_healthy(win):
    win.extensions.macro = True
    win.doc.undo.beginMacro("x")
    win.extensions._ended()
    assert not win.extensions.macro
    place = win.doc.copy("scene", pony(win))
    win.doc.patch("x", "scene", pony(win), ["name"], "Другая")
    win.doc.undo.undo()
    assert win.doc.data["scene"][pony(win)] == place
    assert ext.has_extensions("/nonexistent") is False


def test_many_edits_are_told_once(win):
    from pg_editor.core import presets
    told = []
    win.doc.changed.connect(lambda section, ids: told.append(len(ids)))
    win.doc.hold()
    made = [presets.create(win.doc, "cube") for _ in range(50)]
    assert told == []
    win.doc.release()
    assert told == [50] and win.doc.selection["scene"] == [made[-1]] and made[0] in win.hierarchy.items
    for _ in range(50):
        win.doc.undo.undo()
    assert made[0] not in win.hierarchy.items

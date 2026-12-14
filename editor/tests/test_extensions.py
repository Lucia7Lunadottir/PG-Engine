"""Расширения редактора на C#: от файла до кнопки."""
import pytest

from helpers import pony, rows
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
    """(окно, рисование) с этой надписью — окна расширений рисует движок интерфейса, своих кнопок Qt у них нет."""
    def fits(shown):                # длинная надпись в узком окне переносится: её первая строка — начало
        return shown == text or len(shown) >= 6 and text.startswith(shown)
    return next(((v, d) for v in where.findChildren(ExtensionView) for d in v.picture.draws if fits(d.get("text") or "")), None)


def click(view, x, y):
    for held in (False, True, False):
        view.said.emit({"type": "mouse", "x": x, "y": y, "held": held})


def press(where, text):
    view, d = button(where, text)
    x, y, w, h = d["box"]
    click(view, x + w / 2, y + h / 2)


def slide(where, label, part):
    """Ползунок справа от подписи: щёлкнуть по дорожке на этой доле (0 — слева, 1 — справа)."""
    view, d = button(where, label)
    _x, y, _w, h = d["box"]
    left, right = 140, view.width() - 16
    click(view, left + (right - left) * part, y + h / 2)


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
    press(win, "Посадить")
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
    slide(win, "Сколько", 1.0)                                   # до конца дорожки: 20
    idle(win)
    press(win, "Посадить")
    wait(lambda: len(trees(win)) == 20)
    idle(win)
    win.doc.select("scene", [pony(win)])
    wait(lambda: button(win, "Pony") is not None)


@built
def test_crash_is_explained_and_everything_lives(garden):
    win = garden
    win.extensions.run_menu("Мои/Сломать")
    wait(lambda: errors(win))
    assert "ой-ой" in errors(win)[0] and "Planter.cs" in errors(win)[0]
    open_window(win)
    win.extensions.windows.docks["window:Planter"].close()               # закрыл человек
    wait(lambda: "window:Planter" not in win.extensions.windows.docks)
    open_window(win)
    win.extensions.run_menu("Мои/Закрыть")                       # закрыл сам код
    wait(lambda: "window:Planter" not in win.extensions.windows.docks)


@built
def test_component_editor_in_inspector(garden):
    from pg_editor.core import presets
    win = garden
    lamp = presets.create(win.doc, "lamp")
    wait(lambda: button(win.inspector, "Вдвое ярче") is not None)
    idle(win)
    pause(500)                                                   # «Свойства» перестраиваются после создания лампы
    intensity = lambda: win.doc.data["scene"][lamp]["components"]["Light"]["Intensity"]         # noqa: E731
    start = intensity()
    press(win.inspector, "Вдвое ярче")
    wait(lambda: intensity() == start * 2)
    slide(win.inspector, "Сила", 0.0)                            # связанное поле меняет компонент
    wait(lambda: intensity() == 0)
    idle(win)
    dock = win.extensions.windows.docks["builtin:inspector"]
    dock.setFloating(True)
    dock.resize(460, 1200)
    dock.show()
    view = win.extensions.windows.views["builtin:inspector"]      # и в новых «Свойствах» — настоящей кнопкой Qt, под полями Light
    wait(lambda: view.widget_of("Вдвое ярче") is not None, 20000)
    view.widget_of("Вдвое ярче").click()
    wait(lambda: intensity() == 0 and not win.extensions.busy)   # 0 · 2 = 0: нажали без ошибки
    win.doc.patch("x", "scene", lamp, ["components", "Light", "Intensity"], 3.0)
    idle(win)
    pause(300)
    view.widget_of("Вдвое ярче").click()
    wait(lambda: intensity() == 6)
    idle(win)
    win.doc.delete("x", "scene", [lamp])
    pause(400)
    assert not errors(win), errors(win)


@built
def test_code_is_not_run_until_the_person_builds_it(game, tmp_path):     # noqa: F811
    (tmp_path / "Editor").mkdir()
    (tmp_path / "Editor/Planter.cs").write_text(CODE)
    game.workspace.show_project(tmp_path)
    assert not game.extensions.mine                              # работают только встроенные окна, её код — нет
    game.play.build()
    wait(lambda: game.extensions.windows.editors, 60000)
    game.workspace.show_project(tmp_path)                        # своё, собранное здесь — запускается само
    wait(lambda: game.extensions.windows.editors)
    game.extensions.stop()
    (tmp_path / "Editor/Planter.cs").write_text(CODE + "// изменили без меня")
    game.workspace.show_project(tmp_path)
    assert not game.extensions.mine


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
    press(game, "Поставить кубы в ряд")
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
    assert told == [50] and win.doc.selection["scene"] == [made[-1]] and made[0] in rows(win)
    for _ in range(50):
        win.doc.undo.undo()
    assert made[0] not in rows(win)


def test_window_follows_the_equestria_theme(win):
    """Сменили персонажа (тему Equestria OS) — окна на новом интерфейсе получают её цвета сразу, без переоткрытия."""
    from conftest import _themes
    view = ExtensionView()
    told = []
    view.said.connect(told.append)
    before = _themes.name
    try:
        _themes.apply("Rainbow Dash")
        dash = [m for m in told if m["type"] == "theme"][-1]["colors"]
        _themes.apply("Rarity")
        rarity = [m for m in told if m["type"] == "theme"][-1]["colors"]
    finally:
        _themes.apply(before)
    assert set(dash) == {"text", "dim", "field", "button", "accent", "back"}
    assert dash["accent"] != rarity["accent"]                    # цвета — свои у каждого персонажа


def test_window_takes_only_its_own_keys():
    """Окно на C# забирает у редактора только свои клавиши (Delete — удалить ключ), без Ctrl и Alt; остальные — редактору."""
    from PyQt6.QtCore import QEvent, Qt
    from PyQt6.QtGui import QKeyEvent
    from pg_editor.panels.extensions.view_keys import WindowKeys

    def press(key, text="", held=Qt.KeyboardModifier.NoModifier):
        return QKeyEvent(QEvent.Type.KeyPress, key, held, text)
    keys = WindowKeys()
    assert not keys.takes(press(Qt.Key.Key_Delete))                # окно ничего не просило: Delete — редактору
    keys.wanted = frozenset(("Delete", "f", "а"))
    assert keys.takes(press(Qt.Key.Key_Delete)) and keys.takes(press(Qt.Key.Key_F, "F")) and keys.takes(press(Qt.Key.Key_F, "а"))
    assert not keys.takes(press(Qt.Key.Key_X, "x"))
    assert not keys.takes(press(Qt.Key.Key_F, "f", Qt.KeyboardModifier.ControlModifier))       # Ctrl+F — уже не клавиша окна


def test_gate_keeps_only_the_last_move_while_the_windows_are_busy():
    """Её 15.12: бегунок Timeline «доезжал» после того, как мышь отпустили, — движения стояли в очереди. Пока процесс окон
    занят, из движений мыши остаётся последнее, шаги колеса складываются; нажатие и отпускание не теряются."""
    from pg_editor.app.message_gate import MessageGate

    def mouse(x, held, view="t"):
        return {"type": "mouse", "view": view, "x": x, "y": 5, "held": held, "middle": False}
    gate = MessageGate()
    assert gate.take(mouse(10, True), busy=0) == [mouse(10, True)]                 # нажали — сразу
    assert gate.take(mouse(11, True), busy=1) == [] and gate.take(mouse(12, True), busy=1) == []
    assert gate.take(mouse(90, True, "other"), busy=1) == [mouse(90, True, "other")]      # у другого окна своя мышь: это его нажатие
    assert gate.idle() == [mouse(12, True)]                                        # освободился — только последнее движение
    assert gate.take(mouse(13, True), busy=1) == []
    assert gate.take(mouse(13, False), busy=1) == [mouse(13, True), mouse(13, False)]      # отпустили: сначала где была, потом отпускание
    assert gate.idle() == []
    assert gate.take(mouse(14, False), busy=0) == [mouse(14, False)]               # не занят — всё идёт сразу, ничего не откладывается
    wheel = {"type": "wheel", "view": "t", "x": 1, "y": 1, "notches": -1, "ctrl": False, "shift": False, "alt": False}
    assert gate.take(wheel, busy=1) == [] and gate.take(wheel, busy=1) == [] and gate.take(wheel, busy=1) == []
    assert gate.idle() == [{**wheel, "notches": -3}]                               # три шага колеса — одним сообщением
    assert gate.take(wheel, busy=1) == []
    key = {"type": "key", "view": "t", "key": "Delete"}
    assert gate.take(key, busy=1) == [wheel, key]                                  # клавиша — после того, что было до неё
    assert gate.take({"type": "tick", "view": "t"}, busy=1) == [] and gate.take({"type": "tick", "view": "t"}, busy=0) == [{"type": "tick", "view": "t"}]

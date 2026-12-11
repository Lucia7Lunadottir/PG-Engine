import json

import pytest
from PyQt6.QtCore import QEvent, Qt
from PyQt6.QtGui import QKeyEvent
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from pg_editor.app.main_window import MainWindow
from pg_editor.core.input import input_model as model
from pg_editor.engine.link import EngineLink
from pg_editor.core.input import input_bindings as kinds
from pg_editor.panels.input.tree import binding_title
from pg_editor.widgets.keys import key_name
from test_engine import built, wait
from test_play import build, errors, game, give_mover, pause, play, pony_pixel  # noqa: F401
from test_prefabs import project  # noqa: F401
from helpers import pony

NONE = Qt.KeyboardModifier.NoModifier


def key(widget, qt_key, down, scan=0, text=""):
    kind = QEvent.Type.KeyPress if down else QEvent.Type.KeyRelease
    QApplication.sendEvent(widget, QKeyEvent(kind, qt_key, NONE, scan, 0, 0, text))


# --- клавиши ------------------------------------------------------------------------------
@pytest.mark.parametrize("qt_key,scan,expected", [
    (Qt.Key.Key_W, 25, "Key/W"), (0x0426, 25, "Key/W"),            # «Ц» в русской раскладке — та же клавиша W
    (0x0424, 38, "Key/A"), (Qt.Key.Key_Space, 65, "Key/Space"), (Qt.Key.Key_Up, 111, "Key/Up"),
    (Qt.Key.Key_Return, 0, "Key/Enter"), (Qt.Key.Key_J, 0, "Key/J")])
def test_key_names_ignore_layout(qt_key, scan, expected):
    assert key_name(QKeyEvent(QEvent.Type.KeyPress, int(qt_key), NONE, scan, 0, 0)) == expected


# --- файл и код ---------------------------------------------------------------------------
def test_default_file_and_code(project, tmp_path):              # noqa: F811
    win = project
    assert [a["name"] for a in model.ordered(win.doc.data["input"])][:3] == ["Move", "Look", "Jump"]
    code = (tmp_path / ".pg/GameInput.g.cs").read_text()
    assert "public Vector2 Move;" in code and "public ButtonControl Jump;" in code
    win.input_editor.add()
    assert win.isWindowModified()
    win.workspace.save()
    saved = json.loads((tmp_path / model.FILE).read_text())
    assert saved["actions"][-1]["name"] == "Action1" and "Action1" in (tmp_path / ".pg/GameInput.g.cs").read_text()
    win.workspace.new_scene()                                    # новая сцена управление не стирает
    assert any(a["name"] == "Action1" for a in win.doc.data["input"].values())


@pytest.mark.parametrize("bad", ["мусор", "{}", '{"actions":[{}]}', '{"actions":[{"name":"A","type":"?","bindings":[]}]}', '{"actions":[{"name":"A","type":"Button","bindings":[1]}]}'])
def test_bad_file_is_reported_and_kept(project, tmp_path, bad):  # noqa: F811
    win = project
    (tmp_path / model.FILE).write_text(bad)
    win.workspace.load(tmp_path / "Scenes/Main.pgscene")
    assert win.doc.data["input"] == {}
    win.workspace.save()
    assert (tmp_path / model.FILE).read_text() == bad            # чужой испорченный файл не затираем


def test_names_become_csharp_words():
    for good in ("Jump", "Fire2"):
        assert model.valid_name(good, ())
    for bad in ("", "jump", "Прыжок", "Two words", "Device", "Read", "X;", "Jump"):
        assert not model.valid_name(bad, {"Jump"})
    assert "Прыжок" not in model.csharp({"a": {"name": "Прыжок", "type": "Button", "order": 0, "bindings": []}})


# --- вкладка --------------------------------------------------------------------------------
def choose(win, name):
    editor = win.input_editor
    row = next(editor.tree.topLevelItem(i) for i in range(editor.tree.topLevelItemCount()) if editor.tree.topLevelItem(i).text(0) == name)
    editor.tree.setCurrentItem(row)
    return editor


def current(win):
    return win.doc.data["input"][win.input_editor.current]


def binding_row(editor, action, number, part=None):
    """Выделить назначение (или его часть) в дереве, как щелчком."""
    top = next(editor.tree.topLevelItem(i) for i in range(editor.tree.topLevelItemCount()) if editor.tree.topLevelItem(i).text(0) == action)
    row = top.child(number)
    if part is not None:
        row = next(row.child(i) for i in range(row.childCount()) if row.child(i).data(0, Qt.ItemDataRole.UserRole)[2] == part)
    editor.tree.setCurrentItem(row)
    return editor.binding_props


def test_editor_add_rename_bind_undo(project):                   # noqa: F811
    win = project
    win.tabs.setCurrentWidget(win.input_editor)
    editor = choose(win, "Jump")
    assert editor.props.currentIndex() == 0 and editor.action_props.name.text() == "Jump"
    props = binding_row(editor, "Jump", 0)
    assert editor.props.currentIndex() == 1
    props.path_button.choose()                                   # путь: окно со всеми устройствами
    props.path_button.picker._pick("Key/J")
    assert current(win)["bindings"][0]["path"] == "Key/J"
    props = binding_row(editor, "Jump", 1)
    props.path_button.choose()
    props.path_button.picker.listen.setChecked(True)             # «Слушать»: кнопка на геймпаде
    editor.show_gamepads([{"name": "DualSense", "kind": "PlayStation"}], ["Pad/North"])
    assert "DualSense" in editor.pads.text()      # сразу: пока ждём, настоящий наблюдатель геймпадов может сказать «нет»
    wait(lambda: current(win)["bindings"][1]["path"] == "Pad/North", 3000)
    editor.tree.remove_wanted.emit((editor.current, 0, None))
    assert len(current(win)["bindings"]) == 1
    editor = choose(win, "Jump")
    editor.action_props.renamed.emit("Hop")
    assert current(win)["name"] == "Hop"
    editor.action_props.renamed.emit("Move")                     # такое уже есть
    assert current(win)["name"] == "Hop" and editor.action_props.name.text() == "Hop"
    for _ in range(4):
        win.doc.undo.undo()
    assert current(win)["name"] == "Jump" and current(win)["bindings"][0]["path"] == "Key/Space"


def test_binding_kinds_parts_and_conversion():
    for kind, empty in kinds.NEW.items():
        assert kinds.kind_of(empty) == kind
    wasd = {"kind": "keys", "up": "Key/W", "down": "Key/S", "left": "Key/A", "right": "Key/D", "processors": [{"name": "ScaleVector2", "x": 2.0, "y": 2.0}]}
    assert binding_title(wasd) == "WASD" and [k for k, _ in kinds.parts(wasd)] == ["up", "down", "left", "right"]
    shift_w = kinds.convert(wasd, kinds.MOD1)                     # сменили вид — пути и обработка остались
    assert kinds.kind_of(shift_w) == kinds.MOD1 and shift_w["path"] == "Key/W" and shift_w["processors"] == wasd["processors"]
    assert kinds.kind_of({"kind": "control", "path": "Key/W", "with": "Key/Shift"}) == kinds.MOD1    # старые файлы
    axis = kinds.convert(wasd, kinds.AXIS)
    assert (axis["left"], axis["right"]) == ("Key/A", "Key/D") and "up" not in axis
    move = {"name": "Move", "type": "Vector2", "order": 0, "bindings": []}
    assert (kinds.action_type(move), kinds.control_type(move)) == ("Value", "Vector2")
    assert kinds.with_types(move, "Button", "Vector2")["type"] == "Button"
    assert kinds.with_types(move, "PassThrough", "Axis") == {**move, "type": "Axis", "pass": True, "control": "Axis"}
    steps = kinds.added([], "StickDeadzone", kinds.PROCESSORS)
    steps = kinds.moved(kinds.added(steps, "ScaleVector2", kinds.PROCESSORS), 1, -1)
    assert [p["name"] for p in steps] == ["ScaleVector2", "StickDeadzone"] and kinds.changed(steps, 0, "x", 2.0)[0]["x"] == 2.0
    old = kinds.upgraded_action({"name": "Look", "type": "Vector2", "interaction": "MultiTap", "time": .3, "count": 3,
                                 "bindings": [{"kind": "control", "path": "Mouse/Delta", "scale": .1, "invertY": True}]})
    assert old["interactions"] == [{"name": "MultiTap", "tapTime": 0.0, "tapDelay": .3, "tapCount": 3, "pressPoint": 0.0}] and "interaction" not in old
    assert old["bindings"][0]["processors"] == [{"name": "ScaleVector2", "x": .1, "y": .1}, {"name": "InvertVector2", "invertX": False, "invertY": True}]
    assert kinds.with_types(move, "Value", "Stick") == {**move, "type": "Vector2", "control": "Stick"}
    assert kinds.with_types(move, "Value", "Analog")["type"] == "Axis"


def test_editor_delete_last_action(project):                     # noqa: F811
    win = project
    for _ in range(len(win.doc.data["input"])):
        win.input_editor.remove()
    assert win.doc.data["input"] == {} and win.input_editor.props.currentIndex() == 2      # свойств нет — нечего показать
    win.input_editor.remove()
    win.input_editor.add()
    assert current(win)["name"] == "Action1"


def test_delete_key_on_input_tab_does_not_touch_scene(project):  # noqa: F811
    from pg_editor import commands
    win = project
    win.doc.select("scene", [pony(win)])
    win.tabs.setCurrentWidget(win.input_editor)
    win.run(next(c for c in commands.EDIT if c.key == "edit.delete"))
    assert pony(win) in win.doc.data["scene"]


# --- игра ---------------------------------------------------------------------------------------
@built
def test_keyboard_moves_pony(game):                              # noqa: F811
    """Весь путь: клавиша в окне игры -> действие Move -> код на C# -> картинка."""
    game.workspace.new_script(game.script.parent, "mover")
    text = game.script.read_text().replace("in Time time)", "in Time time, in GameInput input)").replace(
        "        // transform", "        transform.Position.X += input.Move.X * Speed * time.Delta;\n"
        "        if (input.Jump.Pressed) transform.Position.Y += 1f;\n        // transform")
    game.script.write_text(text)
    build(game)
    assert not errors(game), errors(game)
    give_mover(game, Speed=1.5)
    play(game)
    view = game.game_view
    wait(lambda: pony_pixel(view.image) is not None)
    still = pony_pixel(view.image)
    pause(400)
    assert abs(pony_pixel(view.image) - still) < 6               # ничего не нажато — стоит
    key(view, 0x0412, True, 40)                                  # «В» русской раскладки = D
    pause(800)
    key(view, 0x0412, False, 40)
    right = pony_pixel(view.image)
    assert right > still + 15
    pause(400)
    assert abs(pony_pixel(view.image) - right) < 12              # отпустили — остановилась
    key(view, Qt.Key.Key_A, True, 38)
    pause(300)
    QApplication.sendEvent(view, __import__("PyQt6.QtGui", fromlist=["QFocusEvent"]).QFocusEvent(QEvent.Type.FocusOut))
    pause(300)
    left = pony_pixel(view.image)
    pause(400)
    assert abs(pony_pixel(view.image) - left) < 6                # ушли из окна — клавиша не залипла
    assert not errors(game), errors(game)


def test_game_keys_do_not_trigger_editor(win):
    """Во время игры буквы, Tab, Esc и Delete достаются игре, а F5 и Ctrl+S — редактору."""
    class Fake:
        waiting, sent = True, []
        frame = cursor = type("S", (), {"connect": lambda *a: None, "disconnect": lambda *a: None})()

        def send(self, **m):
            self.sent.append(m)
    view = win.game_view
    win.tabs.setCurrentWidget(view)
    view.show_session(Fake())
    for qt_key, mods, for_game in ((Qt.Key.Key_W, NONE, True), (Qt.Key.Key_Delete, NONE, True), (Qt.Key.Key_F5, NONE, False),
                                   (Qt.Key.Key_S, Qt.KeyboardModifier.ControlModifier, False)):
        e = QKeyEvent(QEvent.Type.ShortcutOverride, int(qt_key), mods)
        e.ignore()
        QApplication.sendEvent(view, e)
        assert e.isAccepted() is for_game, qt_key
    QTest.keyPress(view, Qt.Key.Key_Tab)
    assert "Key/Tab" in view.pressed
    QTest.mousePress(view, Qt.MouseButton.RightButton)
    assert "Mouse/Right" in Fake.sent[-1]["pressed"]
    view.show_session(None)
    n = len(Fake.sent)
    QTest.keyPress(view, Qt.Key.Key_W)
    assert len(Fake.sent) == n and not view.pressed


@pytest.fixture
def live(tmp_path):
    """Окно с настоящим движком."""
    import conftest
    w = MainWindow(conftest._themes, EngineLink)
    w.show()
    w.workspace.make_project(tmp_path)
    yield w
    w.doc.undo.setClean()
    w.workspace.can_discard = lambda: True
    w.close()
    w.deleteLater()                         # как в conftest.win: закрытое окно не должно жить дальше — иначе его таймеры и
    conftest._app.sendPostedEvents(None, QEvent.Type.DeferredDelete)    # слушатели «Консоли» трогают следующие тесты


@built
def test_game_window_shows_camera_and_follows_edits(live):
    """Игра стоит, а окно «Игра» всё равно показывает вид из камеры и замечает правки."""
    live.tabs.setCurrentWidget(live.game_view)
    view = live.game_view
    wait(lambda: view.image is not None and pony_pixel(view.image) is not None)
    first = pony_pixel(view.image)
    live.doc.patch("x", "scene", pony(live), ["components", "Transform", "Position"], [2, .5, 0])
    wait(lambda: pony_pixel(view.image) is not None and pony_pixel(view.image) > first + 30)
    assert not view.playing
    live.tabs.setCurrentWidget(live.scene_page)
    assert live.play.preview is None                             # не видно — не тратим видеокарту
    live.play.toggle()
    wait(lambda: view.playing and view.image is not None)
    live.play.toggle()
    live.tabs.setCurrentWidget(view)
    wait(lambda: live.play.preview and view.image is not None)
    live.workspace.show_project(live.workspace.project)          # открыли проект заново прямо на этой вкладке
    QApplication.processEvents()


@built
def test_game_beside_scene(live):
    live.game_place.put(True)
    assert live.game_place.beside and live.game_view.isVisible() and live.scene_page.isVisible()
    wait(lambda: live.game_view.image is not None)
    live.reset_layout()
    assert live.game_view.isVisible()
    live.play.toggle()
    wait(lambda: live.game_view.playing)
    assert live.tabs.currentWidget() is live.scene_page          # сцена остаётся на виду
    live.play.toggle()
    live.game_place.put(False)
    assert not live.game_place.beside and live.tabs.tabText(1) == "Игра"


# --- наборы, жесты, подробности ---------------------------------------------------------------------
def test_maps(project, tmp_path, monkeypatch):                   # noqa: F811
    from PyQt6.QtWidgets import QInputDialog
    win, editor = project, project.input_editor
    count = editor.tree.topLevelItemCount()
    for bad in ("меню", "Game", ""):
        monkeypatch.setattr(QInputDialog, "getText", lambda *a, n=bad, **k: (n, True))
        editor.maps._add()
    assert model.maps(win.doc.data["input"]) == ["Game"]
    monkeypatch.setattr(QInputDialog, "getText", lambda *a, **k: ("Menu", True))
    editor.maps._add()
    assert model.maps(win.doc.data["input"]) == ["Game", "Menu"] and editor.tree.topLevelItemCount() == 1 and editor.map == "Menu"
    editor.add()
    assert editor.tree.topLevelItemCount() == 2
    editor.maps.chosen.emit("Game")
    assert editor.tree.topLevelItemCount() == count
    monkeypatch.setattr(QInputDialog, "getText", lambda *a, **k: ("World", True))
    editor.maps._rename()
    assert model.maps(win.doc.data["input"]) == ["World", "Menu"]
    win.workspace.save()
    assert 'public const string Menu = "Menu";' in (tmp_path / ".pg/GameInput.g.cs").read_text()
    win.doc.undo.undo()
    editor.maps.chosen.emit("Menu")
    editor.remove()
    editor.remove()
    assert editor.map == "Game" and editor.tree.topLevelItemCount() == count      # пустой набор пропал


def test_interactions(project):                                  # noqa: F811
    editor = choose(project, "Interact")
    stack = editor.action_props.interactions
    stack.added.emit("Hold")
    assert current(project)["interactions"] == [{"name": "Hold", "duration": 0.0, "pressPoint": 0.0}]
    stack.changed.emit(0, "duration", 1.5)
    stack.added.emit("Press")
    stack.changed.emit(1, "behavior", "ReleaseOnly")
    stack.moved.emit(1, -1)
    assert [(i["name"], i.get("behavior"), i.get("duration")) for i in current(project)["interactions"]] == [("Press", "ReleaseOnly", None), ("Hold", None, 1.5)]
    stack.removed.emit(0)
    stack.removed.emit(0)
    assert "interactions" not in current(project)
    props = editor.action_props
    assert props.rows.isRowVisible(props.initial) and not props.rows.isRowVisible(props.control)       # у кнопки — проверка при включении
    props.initial.setChecked(True)
    assert current(project)["initial"] is True
    props.kind.setCurrentIndex(props.kind.findData("Value"))
    props.control.setCurrentIndex(props.control.findData("Stick"))
    props.kind.activated.emit(0)
    assert (current(project)["type"], current(project)["control"]) == ("Vector2", "Stick")
    assert props.rows.isRowVisible(props.control) and not props.rows.isRowVisible(props.initial)
    assert not props.control.model().item(props.control.findData("Pose")).isEnabled()               # VR — устройств пока нет
    assert len(kinds.CONTROL_TYPES) == 20                                                          # все Control Type Input System
    props.control.setCurrentIndex(props.control.findData("Quaternion"))
    props.control.activated.emit(0)
    assert current(project)["type"] == "Quaternion" and "public Quaternion Interact;" in model.csharp(project.doc.data["input"])
    assert set(props.processors.choices) == set()                                                  # у поворота обработки нет
    props.control.setCurrentIndex(props.control.findData("Vector3"))
    props.control.activated.emit(0)
    assert current(project)["type"] == "Vector3" and "ScaleVector3" in props.processors.choices


def test_processors_and_modifiers(project):                       # noqa: F811
    editor = choose(project, "Look")
    props = binding_row(editor, "Look", 1)
    props.processors.added.emit("StickDeadzone")
    assert current(project)["bindings"][1]["processors"][-1] == {"name": "StickDeadzone", "min": 0.0, "max": 0.0}
    props.processors.changed.emit(0, "min", .3)
    assert current(project)["bindings"][1]["processors"][0]["min"] == .3
    props.processors.removed.emit(0)
    assert "processors" not in current(project)["bindings"][1]
    assert set(props.processors.choices) == {"InvertVector2", "NormalizeVector2", "ScaleVector2", "StickDeadzone"}       # только для Vector2
    editor = choose(project, "Move")
    editor.choose(editor.current, 0)                              # WASD: составное — вид и Mode
    assert editor.binding_props.rows.rowCount() == 2
    editor = choose(project, "Jump")
    editor.add_binding(editor.current, kinds.MOD1)                # «＋» → «С модификатором»: сразу выделен модификатор
    assert editor.where[2] == "with" and editor.props.currentIndex() == 1
    editor.binding_props.path_button.picked.emit("Key/Shift")
    assert current(project)["bindings"][-1]["with"] == "Key/Shift"


@built
def test_quick_tap_rebind_and_monitor(game):                     # noqa: F811
    """Нажали и отпустили между кадрами — игра заметила. Переназначенная кнопка сохраняется."""
    game.workspace.new_script(game.script.parent, "mover")
    text = game.script.read_text().replace("in Time time)", "in Time time, in GameInput input)").replace(
        "        // transform", "        if (input.Jump.Performed) { transform.Position.Y += .5f; System.Console.WriteLine(\"JUMP \" + Controls.Label(\"Jump\")); }\n"
        "        if (input.Pause.Performed) Controls.Rebind(\"Jump\");\n        // transform")
    game.script.write_text(text)
    build(game)
    assert not errors(game), errors(game)
    give_mover(game, Speed=1)
    view, heard, states = game.game_view, [], []
    view.monitor.setChecked(True)
    play(game)
    game.play.session.printed.connect(heard.append)
    game.play.session.controls.connect(states.append)
    wait(lambda: states)
    assert states[-1]["maps"] == ["Game"] and "Jump" in view.monitor.report()
    for down in (True, False):
        key(view, Qt.Key.Key_Space, down, 65)
    wait(lambda: any("JUMP Space" in line for line in heard))
    for code, scan in ((Qt.Key.Key_Escape, 9), (Qt.Key.Key_F, 41)):
        for down in (True, False):
            key(view, code, down, scan)
            pause(150)
    saved = game.workspace.project
    wait(lambda: "Key/F" in (open(f"{saved}/.pg/PlayerControls.json").read() if __import__("os").path.exists(f"{saved}/.pg/PlayerControls.json") else ""))
    key(view, Qt.Key.Key_F, True, 41)
    wait(lambda: any("JUMP F" in line for line in heard))
    view.grab()
    assert not errors(game), errors(game)



def test_three_columns_maps_actions_bindings(project):          # noqa: F811
    """Наборы — действия с назначениями и их частями веточками — свойства выбранного (её снимки 10.12)."""
    win = project
    editor = choose(win, "Jump")
    jump = editor.tree.currentItem()
    assert jump.child(0).text(0) == "Space [Клавиатура]" and editor.tree.itemWidget(jump, 1) is not None      # «＋» у действия
    move = next(editor.tree.topLevelItem(i) for i in range(editor.tree.topLevelItemCount()) if editor.tree.topLevelItem(i).text(0) == "Move")
    wasd = move.child(0)
    assert wasd.text(0) == "WASD" and [wasd.child(i).text(0) for i in range(4)] == ["Вверх: W [Клавиатура]", "Вниз: S [Клавиатура]",
                                                                                   "Влево: A [Клавиатура]", "Вправо: D [Клавиатура]"]
    editor.tree.setCurrentItem(wasd.child(0))
    assert editor.binding_props.path_button is not None and editor.binding_props.processors.isHidden()
    editor.tree.setCurrentItem(wasd)
    assert editor.props.currentIndex() == 1 and editor.binding_props.rows.rowCount() == 2        # вид составного
    editor.add_binding(editor.current, kinds.VECTOR)
    assert len(current(win)["bindings"]) == 5 and editor.maps.names() == ["Game"]


# --- любое устройство (её слова 10.12: «не поддерживает все типы устройств») -----------------------------------
def test_any_device_from_the_tree_by_search_and_by_listening(project):        # noqa: F811
    from PyQt6.QtWidgets import QApplication
    win = project
    win.tabs.setCurrentWidget(win.input_editor)
    editor = choose(win, "Jump")
    editor.add_binding(editor.current, kinds.PLAIN)
    button = editor.binding_props.path_button
    button.choose()
    picker = button.picker
    picker.search.setText("L4")                                  # задняя кнопка Steam Deck
    found = [it for it in picker.tree.findItems("Pad/LeftPaddle1", Qt.MatchFlag.MatchRecursive, 1) if not it.isHidden()]
    assert found
    picker.tree.itemActivated.emit(found[0], 0)
    assert current(win)["bindings"][-1]["path"] == "Pad/LeftPaddle1"
    button = editor.binding_props.path_button
    assert "L4" in button.button.text() and button.text.text() == "Pad/LeftPaddle1"        # и списком, и текстом по «T»
    button.typing.setChecked(True)
    button.text.setText("Key/F14")
    button.text.editingFinished.emit()
    assert current(win)["bindings"][-1]["path"] == "Key/F14"
    button = editor.binding_props.path_button
    button.choose()                                              # «Слушать»: клавиша
    button.picker.listen.setChecked(True)
    key(button.picker, Qt.Key.Key_F13, True)
    QApplication.processEvents()
    assert current(win)["bindings"][-1]["path"] == "Key/F13"
    editor = choose(win, "Move")                                 # «Слушать»: стик — для стика выбирается сам стик, а не его ось
    editor.add_binding(editor.current, kinds.PLAIN)
    editor.binding_props.path_button.choose()
    editor.binding_props.path_button.picker.listen.setChecked(True)
    editor.show_gamepads([{"name": "Steam Deck", "kind": "SteamDeck"}], ["Pad/RightStickX", "Pad/RightStick"])
    wait(lambda: current(win)["bindings"][-1]["path"] == "Pad/RightStick", 3000)


def test_escape_stops_listening_but_can_be_chosen_for_pause(win):
    """Её 10.12: WASD перестали двигать — Escape, которым отменяли выбор, записался модификатором. Теперь Escape при
    «Слушать» только отменяет его, а для Pause Escape выбирают в списке."""
    from pg_editor.panels.input.picker import ControlPicker
    picked = []
    picker = ControlPicker(win, "Button", "")
    picker.chosen.connect(picked.append)
    picker.listen.setChecked(True)
    QTest.keyClick(picker, Qt.Key.Key_Escape)
    assert picked == [] and not picker.listen.isChecked()
    found = picker.tree.findItems("Key/Escape", Qt.MatchFlag.MatchRecursive, 1)
    picker.tree.itemActivated.emit(found[0], 0)
    assert picked == ["Key/Escape"]
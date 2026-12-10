import json

import pytest
from PyQt6.QtCore import QEvent, Qt
from PyQt6.QtGui import QKeyEvent
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from pg_editor.app.main_window import MainWindow
from pg_editor.core import input_model as model
from pg_editor.engine.link import EngineLink
from pg_editor.panels.input.rows import ControlRow, NEW, KeyRow, KeysRow, MouseRow, PadRow, PairRow, StickRow, make_row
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


def test_editor_add_rename_bind_undo(project):                   # noqa: F811
    win = project
    win.tabs.setCurrentWidget(win.input_editor)
    editor = choose(win, "Jump")
    assert [type(r) for r in editor.rows] == [KeyRow, PadRow]
    editor.rows[0].button.mousePressEvent(None)                  # «нажмите клавишу»
    assert editor.rows[0].button.listening
    key(editor.rows[0].button, Qt.Key.Key_J, True)
    assert current(win)["bindings"][0]["path"] == "Key/J"
    editor.rows[1].listen.setChecked(True)                       # «нажать на геймпаде»
    editor.show_gamepads([{"name": "DualSense", "kind": "PlayStation"}], ["Pad/North"])
    assert current(win)["bindings"][1]["path"] == "Pad/North" and "DualSense" in editor.pads.text()
    editor.rows[0].removed.emit()
    assert len(current(win)["bindings"]) == 1
    editor.name.setText("Hop")
    editor.name.editingFinished.emit()
    assert current(win)["name"] == "Hop"
    editor.name.setText("Move")                                  # такое уже есть
    editor.name.editingFinished.emit()
    assert current(win)["name"] == "Hop" and editor.name.text() == "Hop"
    for _ in range(4):
        win.doc.undo.undo()
    assert current(win)["name"] == "Jump" and current(win)["bindings"][0]["path"] == "Key/Space"


def test_every_binding_kind_has_row(win):
    assert [type(make_row(b)) for b in NEW.values()] == [KeyRow, PadRow, KeysRow, StickRow, MouseRow, PairRow, ControlRow]


def test_editor_delete_last_action(project):                     # noqa: F811
    win = project
    for _ in range(len(win.doc.data["input"])):
        win.input_editor.remove()
    assert win.doc.data["input"] == {} and not win.input_editor.name.isEnabled()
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
    w.close()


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


def test_gesture(project):                                       # noqa: F811
    editor = choose(project, "Interact")
    bar = editor.gesture
    bar._choose("Hold")
    assert current(project)["interaction"] == "Hold" and current(project)["time"] == .4
    bar.time.setValue(1.5)
    assert current(project)["time"] == 1.5 and bar.box.currentData() == "Hold" and bar.count.isHidden()
    bar._choose("MultiTap")
    bar.count.setValue(3)
    assert (current(project)["count"], current(project)["interaction"]) == (3, "MultiTap")
    bar._choose("Press")
    assert not {"interaction", "time", "count"} & current(project).keys()
    choose(project, "Move")
    assert bar.isHidden()                                        # у стика жестов нет


def test_binding_options(project):                               # noqa: F811
    editor = choose(project, "Look")
    editor.rows[1].more.setChecked(True)
    editor.rows[1].options.deadzone.setValue(.3)
    assert current(project)["bindings"][1]["deadzone"] == .3 and editor.rows[1].more.isChecked()     # не захлопнулось
    editor.rows[1].options.inverts[1].setChecked(True)
    assert current(project)["bindings"][1]["invertY"] is True
    editor.rows[1].options.inverts[1].setChecked(False)
    assert "invertY" not in current(project)["bindings"][1]
    editor = choose(project, "Jump")
    editor.rows[0].options.modifier._pick("Key/Shift")
    assert current(project)["bindings"][0]["with"] == "Key/Shift"
    assert editor.rows[1].options.modifier.findData("Pad/LeftShoulder") > 0
    editor.rows[0].options.set("with", "")
    assert "with" not in current(project)["bindings"][0]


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
    """Наборы — действия с привязками веточками — свойства выбранного: у привязки видна только она, с подробностями."""
    win = project
    editor = choose(win, "Jump")
    jump = editor.tree.currentItem()
    titles = [jump.child(i).text(0) for i in range(jump.childCount())]
    assert titles == ["Space", "Нижняя (A / ✕)"]                 # привязки — веточками под действием
    move = next(editor.tree.topLevelItem(i) for i in range(editor.tree.topLevelItemCount()) if editor.tree.topLevelItem(i).text(0) == "Move")
    assert move.child(0).text(0) == "W / S / A / D"
    assert len(editor.rows) == 2 and editor.name.isVisibleTo(editor)     # действие: имя, тип и все привязки
    editor.tree.setCurrentItem(jump.child(1))
    assert len(editor.rows) == 1 and editor.rows[0].more.isChecked()     # привязка: только она, подробности открыты
    assert not editor.form_box.isVisibleTo(editor)
    editor.tree.setCurrentItem(jump)
    editor.add_binding("input.key")
    jump = choose(win, "Jump").tree.currentItem()
    assert jump.childCount() == 3
    assert editor.maps.names() == ["Game"]


# --- любое устройство (её слова 10.12: «не поддерживает все типы устройств») -----------------------------------
def test_any_device_from_the_tree_by_search_and_by_listening(project):        # noqa: F811
    from PyQt6.QtWidgets import QApplication
    from pg_editor.panels.input.picker import ControlPicker
    win = project
    win.tabs.setCurrentWidget(win.input_editor)
    editor = choose(win, "Jump")
    editor._set_binding(len(current(win)["bindings"]), NEW["input.any"])          # «＋ Чем вызывать» → «Любое устройство…»
    row = editor.rows[-1]
    assert isinstance(row, ControlRow)
    row.choose()
    picker = row.picker
    picker.search.setText("L4")                                  # задняя кнопка Steam Deck
    found = [it for it in picker.tree.findItems("Pad/LeftPaddle1", Qt.MatchFlag.MatchRecursive, 1) if not it.isHidden()]
    assert found
    picker.tree.itemActivated.emit(found[0], 0)
    assert current(win)["bindings"][-1]["path"] == "Pad/LeftPaddle1"
    row = editor.rows[-1]
    assert isinstance(row, ControlRow) and "Pad/LeftPaddle1" in row.button.text()
    row.choose()                                                 # «Слушать»: клавиша
    row.picker.listen.setChecked(True)
    key(row.picker, Qt.Key.Key_F13, True)
    QApplication.processEvents()
    assert current(win)["bindings"][-1]["path"] == "Key/F13"
    editor = choose(win, "Move")                                 # «Слушать»: стик — для стика выбирается сам стик, а не его ось
    editor._set_binding(len(current(win)["bindings"]), NEW["input.any"])
    editor.rows[-1].choose()
    editor.rows[-1].picker.listen.setChecked(True)
    editor.show_gamepads([{"name": "Steam Deck", "kind": "SteamDeck"}], ["Pad/RightStickX", "Pad/RightStick"])
    wait(lambda: current(win)["bindings"][-1]["path"] == "Pad/RightStick", 3000)


def test_escape_cancels_choosing_a_modifier_but_is_a_key_for_pause(win):
    """Её 10.12: WASD перестали двигать — в «вместе с» случайно записался Escape (им отменяли выбор)."""
    from pg_editor.panels.input.options import BindingOptions
    from pg_editor.widgets.key_button import KeyButton
    edits = []
    options = BindingOptions({"kind": "keys", "up": "Key/W", "down": "Key/S", "left": "Key/A", "right": "Key/D"})
    options.edited.connect(edits.append)
    options.show()
    QTest.mouseClick(options.modifier, Qt.MouseButton.LeftButton)
    QTest.keyClick(options.modifier, Qt.Key.Key_Escape)
    assert edits == [] and not options.modifier.listening
    QTest.mouseClick(options.modifier, Qt.MouseButton.LeftButton)
    QTest.keyClick(options.modifier, Qt.Key.Key_Shift)
    assert edits[-1]["with"] == "Key/Shift"
    pause_key, picked = KeyButton(), []
    pause_key.picked.connect(picked.append)
    pause_key.show()
    QTest.mouseClick(pause_key, Qt.MouseButton.LeftButton)
    QTest.keyClick(pause_key, Qt.Key.Key_Escape)
    assert picked == ["Key/Escape"]

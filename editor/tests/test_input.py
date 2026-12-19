import json

import pytest
from PyQt6.QtCore import QEvent, Qt
from PyQt6.QtGui import QKeyEvent
from PyQt6.QtTest import QTest
from PyQt6.QtWidgets import QApplication

from pg_editor.app.main_window import MainWindow
from pg_editor.core.input import input_model
from pg_editor.engine.link import EngineLink
from pg_editor.core.input import input_bindings
from pg_editor.app.input_shown import binding_title
from pg_editor.app.remote_base import RemoteError
from pg_editor.widgets.keys import key_name
from test_engine import built, wait
from test_play import build, errors, game, give_mover, pause, play, pony_pixel  # noqa: F401
from test_prefabs import project  # noqa: F401
from helpers import pony, run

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
    assert [record["name"] for record in input_model.ordered(win.doc.data["input"])][:3] == ["Move", "Look", "Jump"]
    code = (tmp_path / ".pg/GameInput.g.cs").read_text()
    assert "public Vector2 Move;" in code and "public ButtonControl Jump;" in code
    win.input.add()
    assert win.isWindowModified()
    win.workspace.save()
    saved = json.loads((tmp_path / input_model.FILE).read_text())
    assert saved["actions"][-1]["name"] == "Action1" and "Action1" in (tmp_path / ".pg/GameInput.g.cs").read_text()
    win.workspace.new_scene()                                    # новая сцена управление не стирает
    assert any(action["name"] == "Action1" for action in win.doc.data["input"].values())


@pytest.mark.parametrize("bad", ["мусор", "{}", '{"actions":[{}]}', '{"actions":[{"name":"A","type":"?","bindings":[]}]}', '{"actions":[{"name":"A","type":"Button","bindings":[1]}]}'])
def test_bad_file_is_reported_and_kept(project, tmp_path, bad):  # noqa: F811
    win = project
    (tmp_path / input_model.FILE).write_text(bad)
    win.workspace.load(tmp_path / "Scenes/Main.pgscene")
    assert win.doc.data["input"] == {}
    win.workspace.save()
    assert (tmp_path / input_model.FILE).read_text() == bad            # чужой испорченный файл не затираем


def test_names_become_csharp_words():
    for good in ("Jump", "Fire2"):
        assert input_model.valid_name(good, ())
    for bad in ("", "jump", "Прыжок", "Two words", "Device", "Read", "X;", "Jump"):
        assert not input_model.valid_name(bad, {"Jump"})
    assert "Прыжок" not in input_model.csharp({"a": {"name": "Прыжок", "type": "Button", "order": 0, "bindings": []}})


# --- вкладка (само окно — на C#: engine/src/PG.Editor/InputActions; здесь — то, что редактор ему отдаёт и что по его просьбе делает) ---
def choose(win, name, binding=None, part=None):
    """Выбрать действие по имени, его назначение (номер) или часть составного — как щелчком в дереве окна."""
    action = next(action_id for action_id, action in win.doc.data["input"].items() if action["name"] == name)
    run(win, "input_choose", action=action, binding=-1 if binding is None else binding, part=part or "")
    return win.input


def current(win):
    return win.doc.data["input"][win.input.current]


def props(win):
    """Свойства выбранного, как их получает окно."""
    return win.input.state()["props"]


def test_editor_add_rename_bind_undo(project):                   # noqa: F811
    win = project
    win.tabs.setCurrentWidget(win.input.host)
    link = choose(win, "Jump")
    assert props(win)["kind"] == "action" and props(win)["name"] == "Jump"
    choose(win, "Jump", 0)
    assert props(win)["kind"] == "binding"
    run(win, "input_path", path="Key/J")                         # путь: выбрали в окне со всеми устройствами
    assert current(win)["bindings"][0]["path"] == "Key/J"
    choose(win, "Jump", 1)
    run(win, "input_listen", on=True)                            # «Слушать»: кнопка на геймпаде
    link.show_gamepads([{"name": "DualSense", "kind": "PlayStation"}], ["Pad/North"])
    assert "DualSense" in link.state()["pads"]    # сразу: пока ждём, настоящий наблюдатель геймпадов может сказать «нет»
    wait(lambda: current(win)["bindings"][1]["path"] == "Pad/North", 3000)
    assert not link.state()["listening"]                         # услышали — больше не слушаем
    run(win, "input_remove", action=link.current, binding=0)
    assert len(current(win)["bindings"]) == 1
    choose(win, "Jump")
    assert run(win, "input_rename", name="Hop")
    assert current(win)["name"] == "Hop"
    assert not run(win, "input_rename", name="Move")             # такое уже есть
    assert current(win)["name"] == "Hop" and props(win)["name"] == "Hop"
    for _ in range(4):
        win.doc.undo.undo()
    assert current(win)["name"] == "Jump" and current(win)["bindings"][0]["path"] == "Key/Space"


def test_binding_kinds_parts_and_conversion():
    for kind, empty in input_bindings.NEW.items():
        assert input_bindings.kind_of(empty) == kind
    wasd = {"kind": "keys", "up": "Key/W", "down": "Key/S", "left": "Key/A", "right": "Key/D", "processors": [{"name": "ScaleVector2", "x": 2.0, "y": 2.0}]}
    assert binding_title(wasd) == "WASD" and [part_name for part_name, _ in input_bindings.parts(wasd)] == ["up", "down", "left", "right"]
    shift_w = input_bindings.convert(wasd, input_bindings.MOD1)                     # сменили вид — пути и обработка остались
    assert input_bindings.kind_of(shift_w) == input_bindings.MOD1 and shift_w["path"] == "Key/W" and shift_w["processors"] == wasd["processors"]
    assert input_bindings.kind_of({"kind": "control", "path": "Key/W", "with": "Key/Shift"}) == input_bindings.MOD1    # старые файлы
    axis = input_bindings.convert(wasd, input_bindings.AXIS)
    assert (axis["left"], axis["right"]) == ("Key/A", "Key/D") and "up" not in axis
    move = {"name": "Move", "type": "Vector2", "order": 0, "bindings": []}
    assert (input_bindings.action_type(move), input_bindings.control_type(move)) == ("Value", "Vector2")
    assert input_bindings.with_types(move, "Button", "Vector2")["type"] == "Button"
    assert input_bindings.with_types(move, "PassThrough", "Axis") == {**move, "type": "Axis", "pass": True, "control": "Axis"}
    steps = input_bindings.added([], "StickDeadzone", input_bindings.PROCESSORS)
    steps = input_bindings.moved(input_bindings.added(steps, "ScaleVector2", input_bindings.PROCESSORS), 1, -1)
    assert [step["name"] for step in steps] == ["ScaleVector2", "StickDeadzone"] and input_bindings.changed(steps, 0, "x", 2.0)[0]["x"] == 2.0
    old = input_bindings.upgraded_action({"name": "Look", "type": "Vector2", "interaction": "MultiTap", "time": .3, "count": 3,
                                 "bindings": [{"kind": "control", "path": "Mouse/Delta", "scale": .1, "invertY": True}]})
    assert old["interactions"] == [{"name": "MultiTap", "tapTime": 0.0, "tapDelay": .3, "tapCount": 3, "pressPoint": 0.0}] and "interaction" not in old
    assert old["bindings"][0]["processors"] == [{"name": "ScaleVector2", "x": .1, "y": .1}, {"name": "InvertVector2", "invertX": False, "invertY": True}]
    assert input_bindings.with_types(move, "Value", "Stick") == {**move, "type": "Vector2", "control": "Stick"}
    assert input_bindings.with_types(move, "Value", "Analog")["type"] == "Axis"


def test_editor_delete_last_action(project):                     # noqa: F811
    win = project
    for _ in range(len(win.doc.data["input"])):
        win.input.remove()
    assert win.doc.data["input"] == {} and props(win) is None    # свойств нет — нечего показать
    win.input.remove()
    win.input.add()
    assert current(win)["name"] == "Action1"


def test_delete_key_on_input_tab_does_not_touch_scene(project):  # noqa: F811
    from pg_editor import commands
    win = project
    win.doc.select("scene", [pony(win)])
    win.tabs.setCurrentWidget(win.input.host)
    win.run(next(event for event in commands.EDIT if event.key == "edit.delete"))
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
        frame = cursor = type("S", (), {"connect": lambda *arguments: None, "disconnect": lambda *arguments: None})()

        def send(self, **options):
            self.sent.append(options)
    view = win.game_view
    win.tabs.setCurrentWidget(view)
    view.show_session(Fake())
    for qt_key, mods, for_game in ((Qt.Key.Key_W, NONE, True), (Qt.Key.Key_Delete, NONE, True), (Qt.Key.Key_F5, NONE, False),
                                   (Qt.Key.Key_S, Qt.KeyboardModifier.ControlModifier, False)):
        event = QKeyEvent(QEvent.Type.ShortcutOverride, int(qt_key), mods)
        event.ignore()
        QApplication.sendEvent(view, event)
        assert event.isAccepted() is for_game, qt_key
    QTest.keyPress(view, Qt.Key.Key_Tab)
    assert "Key/Tab" in view.pressed
    QTest.mousePress(view, Qt.MouseButton.RightButton)
    assert "Mouse/Right" in Fake.sent[-1]["pressed"]
    view.show_session(None)
    count = len(Fake.sent)
    QTest.keyPress(view, Qt.Key.Key_W)
    assert len(Fake.sent) == count and not view.pressed


@pytest.fixture
def live(tmp_path):
    """Окно с настоящим движком."""
    import conftest
    main_window = MainWindow(conftest._themes, EngineLink)
    main_window.show()
    main_window.workspace.make_project(tmp_path)
    yield main_window
    main_window.doc.undo.setClean()
    main_window.workspace.can_discard = lambda: True
    main_window.close()
    main_window.deleteLater()                         # как в conftest.win: закрытое окно не должно жить дальше — иначе его таймеры и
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
    assert live.scene_page.isVisible() and live.game_view.isVisible()      # сцена остаётся на виду рядом с игрой
    live.play.toggle()
    live.game_place.put(False)
    assert not live.game_place.beside and live.tabs.tabText(1) == "Игра"


# --- наборы, жесты, подробности ---------------------------------------------------------------------
def test_maps(project, tmp_path):                                # noqa: F811
    win, link = project, project.input
    count = len(link.state()["actions"])
    for bad in ("меню", "Game", ""):                             # имя набора станет словом в C#; повторять нельзя
        assert not run(win, "input_add_map", name=bad)
    assert input_model.maps(win.doc.data["input"]) == ["Game"]
    assert run(win, "input_add_map", name="Menu")
    assert link.state()["maps"] == ["Game", "Menu"] and len(link.state()["actions"]) == 1 and link.map == "Menu"
    run(win, "input_add")
    assert len(link.state()["actions"]) == 2
    run(win, "input_map", name="Game")
    assert len(link.state()["actions"]) == count
    assert run(win, "input_rename_map", old="Game", new="World") and not run(win, "input_rename_map", old="World", new="Menu")
    assert input_model.maps(win.doc.data["input"]) == ["World", "Menu"]
    win.workspace.save()
    assert 'public const string Menu = "Menu";' in (tmp_path / ".pg/GameInput.g.cs").read_text()
    win.doc.undo.undo()
    run(win, "input_map", name="Menu")
    link.remove()
    link.remove()
    assert link.map == "Game" and len(link.state()["actions"]) == count        # пустой набор пропал


def test_interactions(project):                                  # noqa: F811
    win = project
    choose(win, "Interact")
    run(win, "input_stack_add", list="interactions", name="Hold")
    assert current(win)["interactions"] == [{"name": "Hold", "duration": 0.0, "pressPoint": 0.0}]
    shown = props(win)["interactions"]["items"][0]
    assert shown["title"] == "Держать" and [(field["key"], field["kind"]) for field in shown["fields"]] == [("duration", "float"), ("pressPoint", "float")]
    assert shown["fields"][0]["hint"]                            # 0 — из «Настроек проекта»: поле это подсказывает
    run(win, "input_stack_change", list="interactions", index=0, key="duration", value=1.5)
    run(win, "input_stack_add", list="interactions", name="Press")
    run(win, "input_stack_change", list="interactions", index=1, key="behavior", value="ReleaseOnly")
    run(win, "input_stack_move", list="interactions", index=1, step=-1)
    assert [(interaction["name"], interaction.get("behavior"), interaction.get("duration")) for interaction in current(win)["interactions"]] == [("Press", "ReleaseOnly", None), ("Hold", None, 1.5)]
    assert props(win)["interactions"]["items"][0]["fields"][0]["kind"] == "choice"
    run(win, "input_stack_remove", list="interactions", index=0)
    run(win, "input_stack_remove", list="interactions", index=0)
    assert "interactions" not in current(win)
    assert props(win)["show_initial"] and not props(win)["show_control"]       # у кнопки — проверка при включении
    run(win, "input_initial", on=True)
    assert current(win)["initial"] is True
    run(win, "input_types", action_type="Value", control_type="Stick")
    assert (current(win)["type"], current(win)["control"]) == ("Vector2", "Stick")
    assert props(win)["show_control"] and not props(win)["show_initial"]
    assert next(control_type for control_type in props(win)["control_types"] if control_type[0] == "Pose")[2] is False      # VR — устройств пока нет
    with pytest.raises(RemoteError):
        run(win, "input_types", action_type="Value", control_type="Pose")
    assert len(input_bindings.CONTROL_TYPES) == 20                                                 # все Control Type Input System
    run(win, "input_types", action_type="Value", control_type="Quaternion")
    assert current(win)["type"] == "Quaternion" and "public Quaternion Interact;" in input_model.csharp(win.doc.data["input"])
    assert props(win)["processors"]["choices"] == []                                      # у поворота обработки нет
    run(win, "input_types", action_type="Value", control_type="Vector3")
    assert current(win)["type"] == "Vector3" and "ScaleVector3" in [choice[0] for choice in props(win)["processors"]["choices"]]


def test_processors_and_modifiers(project):                       # noqa: F811
    win = project
    choose(win, "Look", 1)
    run(win, "input_stack_add", list="processors", name="StickDeadzone")
    assert current(win)["bindings"][1]["processors"][-1] == {"name": "StickDeadzone", "min": 0.0, "max": 0.0}
    run(win, "input_stack_change", list="processors", index=0, key="min", value=.3)
    assert current(win)["bindings"][1]["processors"][0]["min"] == .3
    run(win, "input_stack_remove", list="processors", index=0)
    assert "processors" not in current(win)["bindings"][1]
    assert {choice[0] for choice in props(win)["processors"]["choices"]} == {"InvertVector2", "NormalizeVector2", "ScaleVector2", "StickDeadzone"}       # только для Vector2
    choose(win, "Move", 0)                                        # WASD: составное — вид и Mode
    whole = props(win)["composite"]
    assert whole["type"] == input_bindings.VECTOR and [param["key"] for param in whole["params"]] == ["mode"] and props(win)["path"] is None
    run(win, "input_param", key="mode", value="Analog")
    assert current(win)["bindings"][0]["mode"] == "Analog"
    run(win, "input_composite", kind=input_bindings.MOD1)                  # сменили вид — пути остались
    assert input_bindings.kind_of(current(win)["bindings"][0]) == input_bindings.MOD1 and current(win)["bindings"][0]["path"] == "Key/W"
    link = choose(win, "Jump")
    run(win, "input_bind", action=link.current, kind=input_bindings.MOD1)  # «＋» → «С модификатором»: сразу выделен модификатор
    assert link.where[2] == "with" and props(win)["kind"] == "binding" and props(win)["part"]["value"] == "with"
    run(win, "input_path", path="Key/Shift")
    assert current(win)["bindings"][-1]["with"] == "Key/Shift"
    run(win, "input_part", part="path")                           # сменили часть: пути двух частей поменялись местами
    assert (current(win)["bindings"][-1]["with"], current(win)["bindings"][-1]["path"]) == ("", "Key/Shift")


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
    link = choose(win, "Jump")
    rows = {action["name"]: action for action in link.state()["actions"]}
    assert rows["Jump"]["bindings"][0]["title"] == "Space [Клавиатура]"
    assert [kind[0] for kind in rows["Jump"]["kinds"]] == [input_bindings.PLAIN, input_bindings.MOD1, input_bindings.MOD2]          # что добавляет «＋» у кнопки
    wasd = rows["Move"]["bindings"][0]
    assert wasd["title"] == "WASD" and [part[1] for part in wasd["parts"]] == ["Вверх: W [Клавиатура]", "Вниз: S [Клавиатура]",
                                                                         "Влево: A [Клавиатура]", "Вправо: D [Клавиатура]"]
    choose(win, "Move", 0, "up")
    assert props(win)["path"]["value"] == "Key/W" and props(win)["processors"] is None            # у части составного обработки нет
    choose(win, "Move", 0)
    assert props(win)["kind"] == "binding" and props(win)["composite"] is not None                # вид составного
    run(win, "input_bind", action=link.current, kind=input_bindings.VECTOR)
    assert len(current(win)["bindings"]) == 5 and link.state()["maps"] == ["Game"]


# --- любое устройство (её слова 10.12: «не поддерживает все типы устройств») -----------------------------------
def pressed(qt_key, scan=0):
    return QKeyEvent(QEvent.Type.KeyPress, int(qt_key), NONE, scan, 0, 0)


def clicked(button):
    from PyQt6.QtCore import QPointF
    from PyQt6.QtGui import QMouseEvent
    return QMouseEvent(QEvent.Type.MouseButtonPress, QPointF(5, 5), QPointF(5, 5), button, button, NONE)


def test_any_device_from_the_tree_by_search_and_by_listening(project):        # noqa: F811
    win = project
    win.tabs.setCurrentWidget(win.input.host)
    link = choose(win, "Jump")
    run(win, "input_bind", action=link.current, kind=input_bindings.PLAIN)
    devices = run(win, "input_devices")                          # дерево окна «Чем вызывать действие»; поиск по нему — в самом окне
    titles = {control[0]: control[1] for device in devices for group in device["groups"] for control in group["controls"]}
    assert "L4" in titles["Pad/LeftPaddle1"]                     # задняя кнопка Steam Deck
    sticks = next(group for device in devices for group in device["groups"] if "Pad/LeftStick" in [control[0] for control in group["controls"]])
    assert not sticks["fits"]                                    # стик для кнопки не подходит
    run(win, "input_path", path="Pad/LeftPaddle1")
    assert current(win)["bindings"][-1]["path"] == "Pad/LeftPaddle1"
    assert "L4" in props(win)["path"]["title"] and props(win)["path"]["value"] == "Pad/LeftPaddle1"        # и списком, и текстом по «T»
    run(win, "input_path", path="Key/F14")
    assert current(win)["bindings"][-1]["path"] == "Key/F14"
    run(win, "input_listen", on=True)                            # «Слушать»: клавиша — её ловит редактор, по месту на клавиатуре
    assert link.listener.pressed(pressed(0x0426, 25))                    # «Ц» в русской раскладке — та же клавиша W
    assert current(win)["bindings"][-1]["path"] == "Key/W" and not link.listening
    run(win, "input_listen", on=True)                            # кнопка мыши: правая — редактору, левая — окну (ею выключают «Слушать»)
    assert not link.listener.pressed(clicked(Qt.MouseButton.LeftButton)) and link.listening
    assert link.listener.pressed(clicked(Qt.MouseButton.RightButton))
    assert current(win)["bindings"][-1]["path"] == "Mouse/Right"
    link = choose(win, "Move")                                   # «Слушать»: стик — для стика выбирается сам стик, а не его ось
    run(win, "input_bind", action=link.current, kind=input_bindings.PLAIN)
    run(win, "input_listen", on=True)
    link.show_gamepads([{"name": "Steam Deck", "kind": "SteamDeck"}], ["Pad/RightStickX", "Pad/RightStick"])
    wait(lambda: current(win)["bindings"][-1]["path"] == "Pad/RightStick", 3000)


def test_escape_stops_listening_but_can_be_chosen_for_pause(project):        # noqa: F811
    """Её 10.12: WASD перестали двигать — Escape, которым отменяли выбор, записался модификатором. Теперь Escape при
    «Слушать» только отменяет его, а для Pause Escape выбирают в списке."""
    win = project
    link = choose(win, "Jump", 0)
    run(win, "input_listen", on=True)
    assert link.listener.pressed(pressed(Qt.Key.Key_Escape, 9))
    assert current(win)["bindings"][0]["path"] == "Key/Space" and not link.listening
    run(win, "input_path", path="Key/Escape")
    assert current(win)["bindings"][0]["path"] == "Key/Escape"
    choose(win, "Jump")                                          # выбрано действие, а не назначение: слушать нечему
    run(win, "input_listen", on=True)
    assert not link.listening

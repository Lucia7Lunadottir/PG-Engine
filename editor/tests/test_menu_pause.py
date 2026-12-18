import json, shutil
from test_engine import built, wait
from test_play import game, play, pause, errors   # noqa: F401
from test_menu_parts import Qt, QTest
from pg_editor.core import presets, prefabs, layout

SRC = "/mnt/Main/Git Projects/Peace in the Abyss PG/Assets"


@built
def test_her_pause_esc_closes_settings_first(game, tmp_path):          # noqa: F811
    """18.12: пауза «Бездна» её графом Pause (действие Pause = Esc). Esc в открытых из паузы настройках закрывал и
    настройки, и паузу сразу: один Esc видели и меню, и игра. Теперь «Назад» достаётся меню, если оно его принимает. И hover: у страницы .box сдвинут transform, мышь искала
    кнопки там, где они были бы без сдвига."""
    import os
    import pytest
    if not os.path.exists(f"{SRC}/Scripts/Logic/Pause.cs") or not os.path.exists(f"{SRC}/Pages/Пауза.html") \
            or not os.path.exists(f"{SRC}/Prefabs/Settings and Quit – Canvas.pgprefab"):
        pytest.skip("нет её проекта Peace in the Abyss PG")
    for folder in ("Textures", "Plugins", "Samples", "TextMesh Pro", "Packages", "Fonts"):
        shutil.copytree(f"{SRC}/{folder}", tmp_path / folder, dirs_exist_ok=True)
    (tmp_path / "Pages").mkdir()
    shutil.copy(f"{SRC}/Pages/Пауза.html", tmp_path / "Pages/Пауза.html")
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    shutil.copy(f"{SRC}/Scripts/Logic/Pause.cs", tmp_path / "Scripts/Pause.cs")
    settings = layout.settings(str(tmp_path))
    shutil.copy(f"{SRC}/../ProjectSettings/Input.pginput", settings / "Input.pginput")
    game.play.build()
    wait(lambda: not game.play.building, 60000)
    assert not errors(game), errors(game)
    doc = game.doc
    panels = f"{SRC}/Prefabs/Settings and Quit – Canvas.pgprefab"        # только «Настройки» и «Выйти?», без меню
    prefabs.instantiate(doc, "Prefabs/Settings and Quit – Canvas.pgprefab", json.load(open(panels, encoding="utf-8")))
    scene = doc.data["scene"]
    named = lambda name, parent=None: next(k for k, v in scene.items() if v["name"] == name and (parent is None or scene[v["parent"]]["name"] == parent))   # noqa: E731
    page = presets.create(doc, "empty")
    doc.patch("x", "scene", page, ["name"], "Бездна – Пауза")
    doc.select("scene", [page])
    game.inspector.add_component("UiDocument")
    holder = presets.create(doc, "empty")
    doc.select("scene", [holder])
    game.inspector.add_component("Pause")
    doc.patch("x", "scene", holder, ["components", "Pause", "PausePanel"], page)
    call = lambda obj, name, value=None: {"object": obj, "call": name, "value": value}   # noqa: E731
    events = [
        {"Element": "resume", "On": "Click", "Call": [call(holder, "Pause.OnPauseChange")]},
        {"Element": "settings", "On": "Click", "Call": [call(named("Settings – Panel"), "GameObject.SetActive", True), call(named("Graphics – Tab"), "Object.Select")]},
        {"Element": "menu", "On": "Click", "Call": [call(holder, "Pause.OnPauseChange"), call(page, "Object.LoadScene", "Scenes/Menu.pgscene")]},
        {"Element": "quit", "On": "Click", "Call": [call(named("Quit – Panel"), "GameObject.SetActive", True), call(named("Back – Button", "Quit – Panel"), "Object.Select")]},
    ]
    doc.patch("x", "scene", page, ["components", "UiDocument", "Page"], "Pages/Пауза.html")
    doc.patch("x", "scene", page, ["components", "UiDocument", "Events"], events)
    doc.patch("x", "scene", page, ["active"], False)
    game.game_view.use_screen("Full HD 1920×1080")
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None, 20000)
    pause(2000)
    def press(*keys):
        for key in keys:
            QTest.keyPress(view, key); pause(150); QTest.keyRelease(view, key); pause(800)
    sky = lambda: view.image.pixelColor(int(view.image.width() * .5), int(view.image.height() * .12)).lightness()   # noqa: E731
    open_sky = sky()
    press(Qt.Key.Key_Escape)
    assert sky() < open_sky - 40                                          # пауза: мир в глубине
    wait(lambda: view.cursor_free, 3000)                                  # в паузе курсор свободен
    from PyQt6.QtCore import QPoint
    settings_button = lambda: view.image.pixelColor(int(view.image.width() * .42), int(view.image.height() * .46)).blue()   # noqa: E731
    before = settings_button()
    QTest.mouseMove(view, QPoint(int(view.width() * .5), int(view.height() * .455)))   # мышь на «Настройки»
    pause(800)
    assert settings_button() > before + 40                                # hover: .box сдвинут transform, мышь всё равно попадает
    QTest.mouseMove(view, QPoint(int(view.width() * .5), int(view.height() * .9)))
    pause(500)
    press(Qt.Key.Key_Down, Qt.Key.Key_Down, Qt.Key.Key_Return)          # «Настройки»
    press(Qt.Key.Key_Escape)                                              # закрыть настройки
    assert sky() < open_sky - 40                                          # пауза осталась
    press(Qt.Key.Key_Escape)                                              # закрыть паузу
    wait(lambda: sky() > open_sky - 20, 5000)                             # игра идёт
    pause(500)
    assert not view.cursor_free                                           # закрыли паузу — курсор снова у героя
    assert not errors(game), errors(game)

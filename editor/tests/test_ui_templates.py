"""«＋ → Интерфейс → Главное меню / Меню паузы»: готовые страницы и объекты, которые сразу работают в игре."""
from test_engine import built, wait
from test_play import game, play, pause, errors   # noqa: F401
from test_menu_parts import Qt, QTest
from test_prefabs import project                  # noqa: F401
from pg_editor.core import ui_templates
from pg_editor.core.field_choices import WHOLE_PAGE


def _named(scene, name):
    return next(key for key, item in scene.items() if item["name"] == name)


def test_templates_write_their_files_and_link_every_button(project, tmp_path):
    win = project
    folder = win.workspace.project
    (tmp_path / "Scenes").mkdir(exist_ok=True)
    (tmp_path / "Scenes/Game.pgscene").write_text("{}")
    (tmp_path / "Scenes/Menu.pgscene").write_text("{}")
    menu_root = ui_templates.create(win.doc, "ui_main_menu", folder, None)
    for relative in ui_templates.FILES:
        assert (tmp_path / relative).exists(), relative
    table = (tmp_path / ui_templates.WORDS).read_text(encoding="utf-8")
    assert table.startswith("key,Russian,English,") and b"\r\n" in (tmp_path / ui_templates.WORDS).read_bytes()
    assert len(table.splitlines()[0].split(",")) == 14                 # ключ и 13 языков, как в её играх
    settings_page = (tmp_path / ui_templates.SETTINGS_PAGE).read_text(encoding="utf-8")
    for call in ("Settings.ReflectionLevel", "Settings.GrassLevel", "Settings.WaterLevel", "Settings.FogLevel", "Settings.LightingLevel"):
        assert f'onchange="{call}"' in settings_page
    (tmp_path / ui_templates.PAUSE_PAGE).write_text("моя пауза", encoding="utf-8")       # её правка не затирается вторым шаблоном
    pause_root = ui_templates.create(win.doc, "ui_pause_menu", folder, None)
    assert (tmp_path / ui_templates.PAUSE_PAGE).read_text(encoding="utf-8") == "моя пауза"
    scene = win.doc.data["scene"]
    assert win.doc.selection["scene"] == [pause_root]
    for root in (menu_root, pause_root):
        own = {key for key, item in scene.items() if item["parent"] == root}
        for key in own:
            for event in scene[key]["components"].get("UiDocument", {}).get("Events", []):
                for call in event["Call"]:
                    assert call["object"] in scene, (scene[key]["name"], event)
        assert any(not scene[key]["active"] for key in own)                 # настройки выключены до кнопки
    pause_page = scene[pause_root]["components"]["PauseMenu"]["Page"]
    assert scene[pause_page]["name"] == "Пауза – Страница" and not scene[pause_page]["active"]
    events = {(event["Element"], event["On"]): event["Call"] for event in scene[pause_page]["components"]["UiDocument"]["Events"]}
    assert events[(WHOLE_PAGE, "Back")][0]["call"] == "PauseMenu.Resume"
    assert events[("menu", "Click")][-1]["value"] == "Scenes/Menu.pgscene"
    menu_page = _named(scene, "Главное меню – Страница")
    play_event = next(event for event in scene[menu_page]["components"]["UiDocument"]["Events"] if event["Element"] == "play")
    assert play_event["Call"][0]["value"] == "Scenes/Game.pgscene"
    assert "MenuCursor" in scene[menu_page]["components"]
    win.doc.undo.undo()
    assert pause_root not in win.doc.data["scene"]                          # весь шаблон — одна отмена


@built
def test_pause_template_works_in_game_with_keys_and_mouse(game):          # noqa: F811
    """Esc — пауза (время стоит, курсор свободен), мышь подсвечивает кнопку, «Настройки» открывают вкладки, Q/E их листают,
    Esc закрывает настройки, потом паузу."""
    ui_templates.create(game.doc, "ui_pause_menu", game.workspace.project, game.doc.path)
    game.game_view.use_screen("Full HD 1920×1080")
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None, 20000)
    pause(1500)

    def press(*keys):
        for key in keys:
            QTest.keyPress(view, key); pause(150); QTest.keyRelease(view, key); pause(700)

    sky = lambda: view.image.pixelColor(int(view.image.width() * .5), int(view.image.height() * .05)).lightness()   # noqa: E731
    open_sky = sky()
    press(Qt.Key.Key_Escape)
    assert sky() < open_sky - 20
    wait(lambda: view.cursor_free, 3000)
    from PyQt6.QtCore import QPoint
    QTest.mouseMove(view, QPoint(int(view.width() * .5), int(view.height() * .455)))
    pause(800)
    QTest.mouseClick(view, Qt.MouseButton.LeftButton, pos=QPoint(int(view.width() * .5), int(view.height() * .455)))   # щёлкнуть «Настройки»
    pause(900)
    press(Qt.Key.Key_E)
    press(Qt.Key.Key_E)
    press(Qt.Key.Key_Escape)                                                  # закрыть настройки
    assert sky() < open_sky - 20                                              # пауза осталась
    press(Qt.Key.Key_Escape)                                                  # закрыть паузу
    wait(lambda: sky() > open_sky - 10, 5000)
    pause(400)
    assert not view.cursor_free
    assert not errors(game), errors(game)


@built
def test_main_menu_template_works_in_game(game):          # noqa: F811
    """Главное меню: курсор свободен, мышь подсвечивает, «Настройки» открываются щелчком, Esc их закрывает, меню остаётся."""
    ui_templates.create(game.doc, "ui_main_menu", game.workspace.project, game.doc.path)
    game.game_view.use_screen("Full HD 1920×1080")
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None, 20000)
    pause(1500)
    from PyQt6.QtCore import QPoint
    wait(lambda: view.cursor_free, 3000)                                      # в меню курсор свободен сразу
    settings_at = QPoint(int(view.width() * .5), int(view.height() * .455))
    QTest.mouseMove(view, settings_at)
    pause(800)
    QTest.mouseClick(view, Qt.MouseButton.LeftButton, pos=settings_at)
    pause(900)
    play_button = lambda: view.image.pixelColor(int(view.image.width() * .5), int(view.image.height() * .38)).blue()   # noqa: E731
    with_settings = play_button()
    QTest.keyPress(view, Qt.Key.Key_Escape); pause(150); QTest.keyRelease(view, Qt.Key.Key_Escape); pause(900)
    assert play_button() > with_settings + 40                                # настройки закрылись: «Играть» снова видно
    assert view.cursor_free                                                   # а меню осталось
    assert not errors(game), errors(game)


@built
def test_tabs_turn_with_her_own_input_action(game):          # noqa: F811
    """Ряд вкладок листается действием «Управления» (TabBar.Next / атрибут tab-next): X листает, E — уже нет."""
    from pathlib import Path
    from pg_editor.core.input import input_bindings, input_model
    ui_templates.create(game.doc, "ui_pause_menu", game.workspace.project, game.doc.path)
    page = Path(game.workspace.project) / ui_templates.SETTINGS_PAGE
    page.write_text(page.read_text(encoding="utf-8").replace('<div class="tabs" tabs>', '<div class="tabs" tabs tab-next="NextTab">'), encoding="utf-8")
    action = input_bindings.upgraded_action({"name": "NextTab", "type": "Button", "order": 99, "bindings": [input_model.control("Key/X")]})
    game.doc.edit("x", "input", {"99": action})
    game.game_view.use_screen("Full HD 1920×1080")
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None or errors(game), 20000)
    assert view.image is not None, (errors(game), [text for _level, text in game.lines][-15:])
    pause(1500)

    def press(key):
        QTest.keyPress(view, key); pause(150); QTest.keyRelease(view, key); pause(800)

    def changed(before):
        after = view.image
        return sum(before.pixel(x, y) != after.pixel(x, y) for x in range(0, after.width(), 8) for y in range(0, after.height(), 8))

    from PyQt6.QtCore import QPoint
    press(Qt.Key.Key_Escape)
    wait(lambda: view.cursor_free, 3000)
    settings_at = QPoint(int(view.width() * .5), int(view.height() * .455))
    QTest.mouseMove(view, settings_at)
    pause(600)
    QTest.mouseClick(view, Qt.MouseButton.LeftButton, pos=settings_at)
    pause(900)
    QTest.mouseMove(view, QPoint(5, 5))                                       # мышь в сторону: подсветка не мешает сравнению
    pause(600)
    before = view.image.copy()
    press(Qt.Key.Key_E)
    assert changed(before) < 40, "E больше не листает: у ряда своё действие"
    press(Qt.Key.Key_X)
    assert changed(before) > 150, "X — действие NextTab — листает"
    assert not errors(game), errors(game)


def test_tab_bar_offers_actions_of_her_input_tab(win):
    """Поля TabBar.Previous / Next — выбор из действий «Управления» по именам (в документе они под номерами), и в старых «Свойствах»."""
    from pg_editor.core import field_choices, schema
    from pg_editor.core.input import input_model
    from pg_editor.widgets.fields import EDITORS
    win.doc.edit("x", "input", input_model.defaults())
    field = next(field for field in schema.COMPONENTS["TabBar"] if field.name == "Next")
    assert field.kind == "input_action"
    offered = [value for value, _title in field_choices.choices(win.doc, None, None, "input_action")]
    assert offered[0] == "" and "Jump" in offered and "0" not in offered
    editor = EDITORS["input_action"](field)
    editor.attach(win)
    editor.set_value("Gone")
    assert [editor.box.itemText(row) for row in range(editor.box.count())][-1] == "Gone"      # удалённое действие видно, его можно сменить

"""«＋ → Интерфейс → Главное меню / Меню паузы»: готовые страницы и объекты, которые сразу работают в игре."""
from test_engine import built, wait
from test_play import game, play, pause, errors   # noqa: F401
from test_menu_parts import Qt, QTest
from test_prefabs import project                  # noqa: F401
from pg_editor.core import ui_templates
from pg_editor.core.field_choices import WHOLE_PAGE

SHOTS = "/tmp/claude-1000/-mnt-NewBaseD-FromSystem-Git-Projects/7923f557-b77d-48e7-8b3f-0edd88b4e55c/scratchpad/template_shots"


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
    import os
    os.makedirs(SHOTS, exist_ok=True)
    ui_templates.create(game.doc, "ui_pause_menu", game.workspace.project, game.doc.path)
    game.game_view.use_screen("Full HD 1920×1080")
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None, 20000)
    pause(1500)

    def press(*keys):
        for key in keys:
            QTest.keyPress(view, key); pause(150); QTest.keyRelease(view, key); pause(700)

    def shot(name):
        view.image.save(f"{SHOTS}/{name}.png")

    sky = lambda: view.image.pixelColor(int(view.image.width() * .5), int(view.image.height() * .05)).lightness()   # noqa: E731
    open_sky = sky()
    shot("0-game")
    press(Qt.Key.Key_Escape)
    shot("1-pause")
    assert sky() < open_sky - 20
    wait(lambda: view.cursor_free, 3000)
    from PyQt6.QtCore import QPoint
    QTest.mouseMove(view, QPoint(int(view.width() * .5), int(view.height() * .455)))
    pause(800)
    shot("2-pause-hover")
    QTest.mouseClick(view, Qt.MouseButton.LeftButton, pos=QPoint(int(view.width() * .5), int(view.height() * .455)))   # щёлкнуть «Настройки»
    pause(900)
    shot("3-settings")
    press(Qt.Key.Key_E)
    shot("4-settings-quality")
    press(Qt.Key.Key_E)
    shot("5-settings-sound")
    press(Qt.Key.Key_Escape)                                                  # закрыть настройки
    shot("6-back-to-pause")
    assert sky() < open_sky - 20                                              # пауза осталась
    press(Qt.Key.Key_Escape)                                                  # закрыть паузу
    wait(lambda: sky() > open_sky - 10, 5000)
    pause(400)
    shot("7-game-again")
    assert not view.cursor_free
    assert not errors(game), errors(game)


@built
def test_main_menu_template_works_in_game(game):          # noqa: F811
    """Главное меню: курсор свободен, мышь подсвечивает, «Настройки» открываются щелчком, Esc их закрывает, меню остаётся."""
    import os
    os.makedirs(SHOTS, exist_ok=True)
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
    view.image.save(f"{SHOTS}/menu-0-hover.png")
    QTest.mouseClick(view, Qt.MouseButton.LeftButton, pos=settings_at)
    pause(900)
    view.image.save(f"{SHOTS}/menu-1-settings.png")
    play_button = lambda: view.image.pixelColor(int(view.image.width() * .5), int(view.image.height() * .38)).blue()   # noqa: E731
    with_settings = play_button()
    QTest.keyPress(view, Qt.Key.Key_Escape); pause(150); QTest.keyRelease(view, Qt.Key.Key_Escape); pause(900)
    view.image.save(f"{SHOTS}/menu-2-closed.png")
    assert play_button() > with_settings + 40                                # настройки закрылись: «Играть» снова видно
    assert view.cursor_free                                                   # а меню осталось
    assert not errors(game), errors(game)

"""Её меню и настройки из World without Time (18.12): EventTrigger, выбор кнопки событием (Selectable.Select) и
настройки игрока (громкость ползунком в децибелах) работают в идущей игре."""
from PyQt6.QtCore import Qt
from PyQt6.QtTest import QTest

from test_canvas import page, put                                  # noqa: F401
from test_engine import built, wait
from test_play import errors, game, pause, play                   # noqa: F401
from test_ui import color

PROBE = """
public partial struct MenuProbe : IComponent
{
    void Update() { Ui.CursorFree = true; }
    public void Report() => Console.WriteLine($"MUSIC {Audio.GetVolume("Music"):0.00}");
}
"""


@built
def test_event_trigger_selects_and_settings_change_volume(page, tmp_path):
    """Enter на первой кнопке — её EventTrigger.OnSubmit выбирает третью; Esc на третьей — OnCancel выбирает вторую;
    Enter на второй — громкость музыки −60 дБ (тишина) и проба пишет её в журнал."""
    win, doc = page.window(), page.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/MenuProbe.cs").write_text(PROBE)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    first_button, second_button, third_button = (put(page, "ui_button", 700, y, 400, 200) for y in (0, 300, 600))
    canvas = next(entity_id for entity_id, entity in doc.data["scene"].items() if "Canvas" in entity["components"])
    doc.select("scene", [canvas])
    win.inspector.add_component("MenuProbe")
    for button_id in (first_button, second_button, third_button):
        doc.patch("x", "scene", button_id, ["components", "Image", "Color"], "#ffffff")
        doc.patch("x", "scene", button_id, ["components", "Button", "SelectedColor"], "#ff0000")
    select = lambda target: [{"object": target, "call": "Object.Select", "value": None}]             # noqa: E731
    doc.patch("x", "scene", first_button, ["components", "EventTrigger"], {"OnSubmit": select(third_button)})
    doc.patch("x", "scene", third_button, ["components", "EventTrigger"], {"OnCancel": select(second_button)})
    doc.patch("x", "scene", second_button, ["components", "Button", "OnClick"], [
        {"object": second_button, "call": "Settings.MusicVolumeDecibels", "value": -60},
        {"object": canvas, "call": "MenuProbe.Report", "value": None},
    ])
    win.game_view.use_screen("Full HD 1920×1080")
    play(win)
    view = win.game_view
    spot = lambda x, y: color(view, x / 1920, y / 1080)          # noqa: E731
    wait(lambda: view.image is not None and spot(900, 700).green() > 200, 20000)

    def key(key_code):
        QTest.keyPress(view, key_code)
        pause(150)
        QTest.keyRelease(view, key_code)
        pause(150)
    key(Qt.Key.Key_Down)                                         # первый шаг — на верхнюю кнопку
    wait(lambda: spot(900, 100).green() < 80, 10000)
    key(Qt.Key.Key_Return)                                       # её EventTrigger.OnSubmit выбирает третью
    wait(lambda: spot(900, 700).green() < 80, 10000)
    assert spot(900, 400).green() > 200
    key(Qt.Key.Key_Escape)                                       # EventTrigger.OnCancel третьей выбирает вторую
    wait(lambda: spot(900, 400).green() < 80, 10000)
    key(Qt.Key.Key_Return)
    wait(lambda: any(line in ("MUSIC 0.00", "MUSIC 0,00") for _level, line in win.lines), 10000)       # запятая — как пишет язык системы
    assert not errors(win), errors(win)


SETTINGS = "/mnt/Main/Git Projects/Peace in the Abyss PG/Assets/Prefabs/Settings – Canvas.pgprefab"


@built
def test_her_imported_settings_menu_plays(game, tmp_path):            # noqa: F811
    """Её «Настройки» из World without Time, перенесённые 18.12 (221 объект: списки, полосы прокрутки, EventTrigger),
    играют без ошибок и видны. Движение полосы прокрутки за списком этим тестом не проверяется."""
    import json
    import os
    import shutil
    import pytest
    from pg_editor.core import prefabs
    if not os.path.exists(SETTINGS):
        pytest.skip("нет её проекта Peace in the Abyss PG")
    shutil.copy(SETTINGS, tmp_path / "Settings.pgprefab")
    content = json.loads((tmp_path / "Settings.pgprefab").read_text())
    win, doc = game, game.doc
    prefabs.instantiate(doc, "Settings.pgprefab", content)
    win.game_view.use_screen("Full HD 1920×1080")
    play(win)
    view = win.game_view
    wait(lambda: view.image is not None, 20000)
    pause(1500)
    image = view.image
    shades = {image.pixelColor(x, y).rgb() for x in range(0, image.width(), 24) for y in range(0, image.height(), 24)}
    assert len(shades) > 4                                          # что-то нарисовано, а не пустой экран
    assert not errors(win), errors(win)


MENU = "/mnt/Main/Git Projects/Peace in the Abyss PG/Assets/Prefabs/Menu – Canvas.pgprefab"


def test_her_menu_settings_button_opens_its_own_panel(win):
    """18.12: в её сцене Menu «Настройки» не открывались — кнопка включала панель образца. После постановки на сцену
    она должна включать «Settings – Panel» своей копии."""
    import json
    import os
    import pytest
    from pg_editor.core import prefabs
    if not os.path.exists(MENU):
        pytest.skip("нет её проекта Peace in the Abyss PG")
    content = json.loads(open(MENU, encoding="utf-8").read())
    prefabs.instantiate(win.doc, "Prefabs/Menu – Canvas.pgprefab", content)
    scene = win.doc.data["scene"]
    button = next(record for record in scene.values() if record["name"] == "Settings – Button")
    target = next(call["object"] for call in button["components"]["Button"]["OnClick"] if call["call"] == "GameObject.SetActive")
    assert scene[target]["name"] == "Settings – Panel"


@built
def test_her_menu_from_scene_opens_settings_panel(game, tmp_path):            # noqa: F811
    """18.12: её меню как в сцене Menu.unity. Выбранная кнопка синеет и показывает значок (вид из её Menu Button.controller);
    «Настройки» включает выключенную в файле панель (GameObject.SetActive) и выбирает вкладку «Графика»; вкладка «Звук»
    показывает ползунки громкости. Снимки — в PG_MENU_SHOTS, если задана."""
    import json
    import os
    import shutil
    import pytest
    from pg_editor.core import prefabs
    if not os.path.exists(MENU):
        pytest.skip("нет её проекта Peace in the Abyss PG")
    project = os.path.dirname(os.path.dirname(MENU))
    for folder in ("Textures", "Plugins", "Samples", "TextMesh Pro", "Packages"):
        if os.path.exists(f"{project}/{folder}"):
            shutil.copytree(f"{project}/{folder}", tmp_path / folder, dirs_exist_ok=True)
    content = json.loads(open(MENU, encoding="utf-8").read())
    win, doc = game, game.doc
    prefabs.instantiate(doc, "Prefabs/Menu – Canvas.pgprefab", content)
    win.game_view.use_screen("Full HD 1920×1080")
    play(win)
    view = win.game_view
    wait(lambda: view.image is not None, 20000)
    pause(2000)
    shots = os.environ.get("PG_MENU_SHOTS")
    if shots:
        view.image.save(f"{shots}/menu.png")
    at = lambda x, y: view.image.pixelColor(int(view.image.width() * x), int(view.image.height() * y))      # noqa: E731

    def press(*keys):
        for key_code in keys:
            QTest.keyPress(view, key_code)
            pause(150)
            QTest.keyRelease(view, key_code)
            pause(600)
    press(Qt.Key.Key_Down, Qt.Key.Key_Down)                     # первый шаг выбирает «Начать игру», второй — «Настройки»
    settings_button = at(0.26, 0.526)
    assert settings_button.blue() > settings_button.red() + 10, settings_button.name()      # выбранная — синяя
    from PyQt6.QtCore import QPoint
    if shots:
        QTest.mouseMove(view, QPoint(int(view.width() * 0.15), int(view.height() * 0.605)))
        pause(800)
        view.image.save(f"{shots}/hover.png")
    QTest.mouseMove(view, QPoint(int(view.width() * 0.15), int(view.height() * 0.684)))       # мышь над «Выходом»
    pause(600)
    press(Qt.Key.Key_Up)                                         # стрелка возвращает выбор на «Настройки»
    blue = [row for row in (0.446, 0.526, 0.605, 0.684) if at(0.26, row).blue() > at(0.26, row).red() + 10]
    assert blue == [0.526], blue                                 # синяя одна: подсветка под мышью снята
    closed = at(0.65, 0.6).lightness()
    press(Qt.Key.Key_Return)
    wait(lambda: abs(at(0.65, 0.6).lightness() - closed) > 30, 10000)          # справа от героя встала панель настроек
    graphics_tab = at(0.38, 0.262)
    assert graphics_tab.blue() > graphics_tab.red() + 10, graphics_tab.name()  # выбор перешёл на вкладку «Графика»
    if shots:
        view.image.save(f"{shots}/settings.png")
    press(Qt.Key.Key_Right, Qt.Key.Key_Return)
    if shots:
        view.image.save(f"{shots}/sound.png")
    assert not errors(win), errors(win)


def test_json_fields_survive_loading():
    """18.12: при открытии сцены вид кнопки (ButtonLooks.States) и кусок спрайта (Image.SpriteRect) заменялись пустой
    строкой — поле описано как строка, а в нём объект. Без вида кнопки меню не подсвечивалось."""
    from pg_editor.core import schema
    looks = {"selected": [{"object": "a", "property": "Alpha", "value": 0.2}]}
    assert schema.fill({"States": looks}, schema.COMPONENTS["ButtonLooks"])["States"] == looks
    assert schema.fill({"SpriteRect": [0.1, 0.1, 0.9, 0.9]}, schema.COMPONENTS["Image"])["SpriteRect"] == [0.1, 0.1, 0.9, 0.9]


def _her_menu_playing(game, tmp_path):
    """Её меню на сцене и запущенная игра: (окно, окно Game, нажать клавиши)."""
    import json
    import os
    import shutil
    from pg_editor.core import prefabs
    project = os.path.dirname(os.path.dirname(MENU))
    for folder in ("Textures", "Plugins", "Samples", "TextMesh Pro", "Packages"):
        if os.path.exists(f"{project}/{folder}"):
            shutil.copytree(f"{project}/{folder}", tmp_path / folder, dirs_exist_ok=True)
    prefabs.instantiate(game.doc, "Prefabs/Menu – Canvas.pgprefab", json.loads(open(MENU, encoding="utf-8").read()))
    game.game_view.use_screen("Full HD 1920×1080")
    play(game)
    view = game.game_view
    wait(lambda: view.image is not None, 20000)
    pause(2000)

    def press(*keys):
        for key_code in keys:
            QTest.keyPress(view, key_code)
            pause(150)
            QTest.keyRelease(view, key_code)
            pause(600)
    return view, press


@built
def test_her_menu_quit_stops_the_game(game, tmp_path):            # noqa: F811
    """18.12: «Выход» в панели вызывал Object.Quit у объекта Manager сцены World without Time — его нет в префабе,
    и вызов молча пропускался. Теперь вызов у самой кнопки: игра останавливается."""
    import os
    import pytest
    if not os.path.exists(MENU):
        pytest.skip("нет её проекта Peace in the Abyss PG")
    _view, press = _her_menu_playing(game, tmp_path)
    press(*[Qt.Key.Key_Down] * 4, Qt.Key.Key_Return)          # «Выход» в меню — панель «Выйти?», выбор на «Назад»
    press(Qt.Key.Key_Down, Qt.Key.Key_Return)                  # «Выход» в панели
    wait(lambda: game.play.session is None, 10000)


@built
def test_her_settings_screen_mode_and_resolution(game, tmp_path):            # noqa: F811
    """18.12: в редакторе режим экрана и разрешение из меню игры ничего не делали. Теперь разрешение — размер картинки
    окна Game, «Полный экран» — окно Game на весь редактор (как Play Maximized), «Окно» — обратно."""
    import os
    import pytest
    if not os.path.exists(MENU):
        pytest.skip("нет её проекта Peace in the Abyss PG")
    view, press = _her_menu_playing(game, tmp_path)
    maximizer = game.maximizer
    press(Qt.Key.Key_Down, Qt.Key.Key_Down, Qt.Key.Key_Return)                  # «Настройки», выбор на вкладке «Графика»
    press(Qt.Key.Key_Down)                                                       # «Режим экрана»
    if os.environ.get("PG_MENU_SHOTS"):
        view.image.save(f"{os.environ['PG_MENU_SHOTS']}/graphics.png")
    row = view.image.pixelColor(int(view.image.width() * .45), int(view.image.height() * .355))
    assert row.blue() > row.red() + 10, row.name()                               # выбранная строка синеет
    press(Qt.Key.Key_Right)                                                      # было «Окно» — стало «Полный экран»
    wait(lambda: maximizer.saved is not None, 5000)                              # окно Game на весь редактор
    press(Qt.Key.Key_Left)                                                       # «Окно»
    wait(lambda: maximizer.saved is None, 5000)                                  # раскладка как была
    press(Qt.Key.Key_Right)
    wait(lambda: maximizer.saved is not None, 5000)
    press(Qt.Key.Key_Down, Qt.Key.Key_Right)                                     # «Разрешение экрана»: следующее
    wait(lambda: view.screens.size not in (None, (1920, 1080)), 5000)          # было 1920 × 1080 — как окно Game
    size = view.screens.size
    game.play.stop()
    assert maximizer.saved is None                                               # остановили Play — раскладка как была
    assert size[0] > 0


@built
def test_her_menu_hover_is_smooth(game, tmp_path):            # noqa: F811
    """18.12: hover был резким. Вид кнопки меняется за 0,25 с, как переход её аниматора: цвет фона и сдвиг надписи
    проходят через промежуточные значения."""
    import os
    import time
    import pytest
    from PyQt6.QtCore import QPoint
    from PyQt6.QtWidgets import QApplication
    if not os.path.exists(MENU):
        pytest.skip("нет её проекта Peace in the Abyss PG")
    view, _press = _her_menu_playing(game, tmp_path)
    at = lambda: view.image.pixelColor(int(view.image.width() * .26), int(view.image.height() * .605)).blue()      # noqa: E731
    QTest.mouseMove(view, QPoint(int(view.width() * 0.8), int(view.height() * 0.9)))
    pause(600)
    before = at()
    QTest.mouseMove(view, QPoint(int(view.width() * 0.15), int(view.height() * 0.605)))         # «Разработчики»
    seen = []
    started = time.perf_counter()
    while time.perf_counter() - started < 1.0:
        QApplication.processEvents()
        seen.append(at())
        time.sleep(0.01)
    after = seen[-1]
    between = {value for value in seen if min(before, after) < value < max(before, after)}
    assert after != before
    assert between, (before, after, sorted(set(seen)))          # были промежуточные кадры, а не скачок


@built
def test_her_settings_checkbox_has_a_box(game, tmp_path):            # noqa: F811
    """18.12: у галочки настроек была видна только «✓», без квадрата. Теперь квадрат со светлой рамкой виден и у снятой."""
    import os
    import pytest
    if not os.path.exists(MENU):
        pytest.skip("нет её проекта Peace in the Abyss PG")
    view, press = _her_menu_playing(game, tmp_path)
    press(Qt.Key.Key_Down, Qt.Key.Key_Down, Qt.Key.Key_Return)                  # «Настройки»
    press(Qt.Key.Key_Down, Qt.Key.Key_Down, Qt.Key.Key_Down, Qt.Key.Key_Return)  # «Вертикальная синхронизация» — снять
    image = view.image
    if os.environ.get("PG_MENU_SHOTS"):
        image.save(f"{os.environ['PG_MENU_SHOTS']}/unchecked.png")
    edge = max(image.pixelColor(int(image.width() * x / 1000), int(image.height() * y / 1000)).lightness()
               for x in range(880, 960, 2) for y in range(380, 560, 4))           # где-то в строке «Вертикальная синхронизация»
    assert edge > 150                                                            # светлая рамка квадрата на месте


@built
def test_her_menu_icon_fades_in(game, tmp_path):            # noqa: F811
    """18.12: значок кнопки появлялся резко. Он проявляется за время перехода аниматора (0,25 с): есть кадры между."""
    import os
    import time
    import pytest
    from PyQt6.QtCore import QPoint
    from PyQt6.QtWidgets import QApplication
    if not os.path.exists(MENU):
        pytest.skip("нет её проекта Peace in the Abyss PG")
    view, _press = _her_menu_playing(game, tmp_path)

    def icon():
        image = view.image
        return max(image.pixelColor(int(image.width() * x / 1000), int(image.height() * y / 1000)).lightness()
                   for x in range(24, 30) for y in range(592, 620, 2))
    QTest.mouseMove(view, QPoint(int(view.width() * 0.8), int(view.height() * 0.9)))           # мышь могла остаться тут с прошлого теста
    pause(600)
    before = icon()
    QTest.mouseMove(view, QPoint(int(view.width() * 0.15), int(view.height() * 0.605)))         # «Разработчики»
    seen = []
    started = time.perf_counter()
    while time.perf_counter() - started < 1.0:
        QApplication.processEvents()
        seen.append(icon())
        time.sleep(0.01)
    after = seen[-1]
    assert after > before + 40, (before, after)                                   # значок появился
    assert {value for value in seen if before + 10 < value < after - 10}, sorted(set(seen))      # и проявлялся постепенно

"""«Играть» целиком: настоящая сборка C# и настоящий движок."""
import logging

import pytest
from PyQt6.QtCore import QElapsedTimer

from helpers import pony, editors
from pg_editor import kit
from pg_editor.core import schema
from pg_editor.engine import scripts
from pg_editor.core.log import log
from test_engine import built, wait

LINE = "// transform.Position.X += Speed * time.Delta;"


@pytest.fixture
def game(win, tmp_path, monkeypatch):
    win.told, win.lines = [], []
    for kind in ("information", "warning"):
        monkeypatch.setattr(f"pg_editor.app.workspace.QMessageBox.{kind}", lambda *arguments: win.told.append(arguments[-1]))

    class Catch(logging.Handler):
        def emit(self, record):
            win.lines.append((record.levelname, record.getMessage()))
    handler = Catch()
    log.addHandler(handler)
    win.workspace.make_project(tmp_path)
    win.script = tmp_path / "Scripts/Mover.cs"
    yield win
    win.play.close()
    log.removeHandler(handler)
    schema.set_project_components({})


def write(win, code):
    """Скрипт Mover с этим кодом внутри системы."""
    if not win.script.exists():
        win.workspace.new_script(win.script.parent, "mover")
    text = scripts.script_text("Mover")
    assert LINE in text
    win.script.write_text(text.replace(LINE, code))


def build(win):
    win.play.build()
    wait(lambda: not win.play.building, 60000)


def give_mover(win, **values):
    win.doc.select("scene", [pony(win)])
    win.inspector.add_component("Mover")
    for name, value in values.items():
        win.doc.patch("x", "scene", pony(win), ["components", "Mover", name], value)


def play(win):
    win.play.toggle()
    wait(lambda: win.play.playing or not win.play.building, 60000)
    wait(lambda: win.game_view.image is not None or not win.play.playing, 20000)
    # на первых кадрах движок готовит шейдеры: нажатия в такую заминку склеились бы в одно
    seen = []
    session = win.play.session
    if win.play.playing and session:
        count = lambda _image: seen.append(1)
        session.frame.connect(count)
        wait(lambda: len(seen) >= 5 or not win.play.playing, 20000)
        session.frame.disconnect(count)


def pause(ms):
    timer = QElapsedTimer()
    timer.start()
    wait(lambda: timer.elapsed() > ms)


def pony_pixel(image):
    """Средний x фиолетовых точек — где сейчас пони."""
    xs = [x for y in range(0, image.height(), 4) for x in range(0, image.width(), 4)
          if (color := image.pixelColor(x, y)).blue() > color.green() + 30 and color.red() > color.green() + 10]
    return sum(xs) / len(xs) if xs else None


def errors(win):
    return [text for level, text in win.lines if level == "ERROR"]


@built
def test_whole_path_from_script_to_moving_pony(game):
    write(game, "transform.Position.X += Speed * time.Delta;")
    build(game)
    assert not errors(game), errors(game)
    assert "Mover" in schema.COMPONENTS
    give_mover(game, Speed=1.0)
    QSpeed = next(field_editor for path, field_editor in editors(game) if path[-1] == "Speed")
    assert QSpeed.box.value() == 1.0
    before = game.doc.copy("scene", pony(game))
    play(game)
    assert game.tabs.currentWidget() is game.game_view
    wait(lambda: pony_pixel(game.game_view.image) is not None)      # шейдеры догружаются в первые доли секунды
    first = pony_pixel(game.game_view.image)
    pause(1000)
    second = pony_pixel(game.game_view.image)
    assert first and second and second > first + 20, (first, second)
    assert game.game_view.fps > 20
    game.play.toggle()
    assert not game.play.playing and game.tabs.currentWidget() is game.scene_page
    assert game.doc.data["scene"][pony(game)] == before         # сцена не изменилась
    assert not errors(game), errors(game)


@built
def test_unchanged_scripts_are_not_built_again(game):
    write(game, "")
    build(game)
    started, run = [], game.play.builder._run
    game.play.builder._run = lambda *arguments: started.append(arguments) or run(*arguments)
    build(game)
    assert not started                                           # ничего не менялось
    write(game, "transform.Position.X += 1;")
    build(game)
    assert started


@built
def test_default_value_from_code(game):
    write(game, "")
    build(game)
    give_mover(game)
    assert game.doc.data["scene"][pony(game)]["components"]["Mover"] == {"Speed": 2.0}


@built
def test_compile_error_names_file_and_line(game):
    write(game, "transform.Positon.X += 1;")
    game.play.toggle()
    wait(lambda: not game.play.building, 60000)
    assert not game.play.playing
    number = game.script.read_text().splitlines().index(next(splitline for splitline in game.script.read_text().splitlines() if "Positon" in splitline)) + 1
    assert any(error.startswith(f"Scripts/Mover.cs:{number} ") and "Positon" in error for error in errors(game)), errors(game)


@built
def test_friendly_error_about_ref(game):
    write(game, "")
    game.script.write_text(game.script.read_text().replace("in Time time", "Time time"))
    build(game)
    assert any("напиши ref" in error for error in errors(game)), errors(game)


@built
def test_runtime_error_is_shown_and_game_goes_on(game):
    write(game, 'throw new Exception("ой");')
    build(game)
    give_mover(game)
    play(game)
    wait(lambda: errors(game))
    assert "Mover.Update" in errors(game)[0] and "ой" in errors(game)[0] and "Mover.cs" in errors(game)[0]
    pause(500)
    assert game.play.playing and len(errors(game)) == 1


@built
def test_print_goes_to_console(game):
    write(game, 'if (time.Total < 0.2f) Console.WriteLine("привет");')
    build(game)
    give_mover(game)
    play(game)
    wait(lambda: ("INFO", "привет") in game.lines)


@built
def test_endless_loop_can_be_stopped(game):
    write(game, "while (time.Delta < 100) { }")
    build(game)
    give_mover(game)
    game.play.toggle()
    wait(lambda: game.play.playing, 60000)
    pause(2500)
    timer = QElapsedTimer()
    timer.start()
    game.play.toggle()
    assert not game.play.playing and timer.elapsed() < 4000


@built
def test_game_process_death_is_survived(game):
    write(game, "Environment.Exit(5);")
    build(game)
    give_mover(game)
    game.play.toggle()
    wait(lambda: game.play.playing, 60000)
    wait(lambda: not game.play.playing)
    assert str(kit.tr("play.crashed")) in errors(game)


@built
def test_play_without_scripts_and_camera(game):
    camera = next(entity_id for entity_id, entity in game.doc.data["scene"].items() if "Camera" in entity["components"])
    game.doc.delete("x", "scene", [camera])
    play(game)
    wait(lambda: str(kit.tr("play.no_camera")) in errors(game))
    assert game.game_view.image is not None


@built
def test_new_field_in_code_reaches_old_objects(game):
    write(game, "")
    build(game)
    give_mover(game)
    game.script.write_text(game.script.read_text().replace("public float Speed = 2f;", "public float Speed = 2f; public int Jumps;"))
    build(game)
    assert game.doc.data["scene"][pony(game)]["components"]["Mover"]["Jumps"] == 0
    assert any(path[-1] == "Jumps" for path, _e in editors(game))
    while game.doc.undo.canUndo():              # старые записи без нового поля не роняют свойства
        game.doc.undo.undo()
    while game.doc.undo.canRedo():
        game.doc.undo.redo()


@built
def test_virtual_camera_follows_moving_pony(game):
    """Пони уезжает, а на картинке остаётся в середине."""
    from pg_editor.core import presets
    write(game, "transform.Position.X += Speed * time.Delta;")
    build(game)
    give_mover(game, Speed=4.0)
    target = pony(game)
    camera = presets.create(game.doc, "vcam")
    editor = next(field_editor for path, field_editor in editors(game) if path[-1] == "Follow")
    editor.search()                                     # окно поиска
    found = next(event for event in editor.picker.everything["scene"] if event.key == target)
    assert found.name == "Pony"
    editor.picker.chosen.emit(found)
    editor.picker.close()
    game.doc.patch("x", "scene", camera, ["components", "VirtualCamera", "LookAt"], target)
    game.doc.patch("x", "scene", camera, ["components", "VirtualCamera", "PositionDamping"], [.05, .05, .05])
    play(game)
    wait(lambda: pony_pixel(game.game_view.image) is not None)
    pause(2500)                                         # без камеры пони уехала бы на 10 метров, за край экрана
    x, middle = pony_pixel(game.game_view.image), game.game_view.image.width() / 2
    assert x is not None and abs(x - middle) < middle * .25, (x, middle)
    assert not errors(game), errors(game)


def purple_y(image):
    """Средний y фиолетовых точек."""
    ys = [y for y in range(0, image.height(), 4) for x in range(0, image.width(), 4)
          if (color := image.pixelColor(x, y)).blue() > color.green() + 30 and color.red() > color.green() + 10]
    return sum(ys) / len(ys) if ys else None


@built
def test_physics_falls_and_rests_on_ground(game):
    """Пони с RigidBody падает и остаётся на земле; сцена в редакторе не меняется."""
    pony_id = pony(game)
    game.doc.patch("x", "scene", pony_id, ["components", "Transform", "Position"], [0, 4, 0])
    game.doc.select("scene", [pony_id])
    game.inspector.add_component("RigidBody")
    game.doc.patch("x", "scene", pony_id, ["components", "RigidBody", "LockRotation"], True)
    play(game)
    wait(lambda: purple_y(game.game_view.image) is not None)
    pause(2000)
    low = purple_y(game.game_view.image)
    pause(500)
    assert low is not None and abs(purple_y(game.game_view.image) - low) < 4           # лежит
    game.play.toggle()
    assert game.doc.data["scene"][pony_id]["components"]["Transform"]["Position"] == [0, 4, 0]
    # там, где лежит пони, стоящая на земле (y = 0.5)
    game.doc.patch("x", "scene", pony_id, ["components", "Transform", "Position"], [0, .5, 0])
    play(game)
    wait(lambda: purple_y(game.game_view.image) is not None)
    pause(500)
    assert abs(purple_y(game.game_view.image) - low) < 6
    assert not errors(game), errors(game)


@built
def test_trigger_reaches_game_code(game):
    """Шар упал в зону — сработала система с Touched."""
    from pg_editor.core import presets
    game.workspace.new_script(game.script.parent, "mover")
    game.script.write_text("""
public struct Mover : IComponent { public float Speed; }
public static class MoverSystem
{
    [System]
    public static void Run(in Mover mover, in Touched touched) => Console.WriteLine($"задели {touched.Trigger}");
}
""")
    build(game)
    assert not errors(game), errors(game)
    zone = presets.create(game.doc, "cube")
    game.doc.patch("x", "scene", zone, ["components", "Collider", "IsTrigger"], True)
    game.doc.patch("x", "scene", zone, ["components", "Transform", "Position"], [2, 2, 0])
    game.doc.select("scene", [zone])
    game.inspector.add_component("Mover")
    ball = presets.create(game.doc, "sphere")
    game.doc.patch("x", "scene", ball, ["components", "Transform", "Position"], [2, 6, 0])
    game.doc.select("scene", [ball])
    game.inspector.add_component("RigidBody")
    play(game)
    wait(lambda: ("INFO", "задели True") in game.lines)
    pause(500)
    assert game.lines.count(("INFO", "задели True")) == 1
    assert not errors(game), errors(game)


@built
def test_edit_while_playing_reaches_the_game(game):
    """Подкрутили скорость — поехала быстрее с того же места; перекрасили — перекрасилась; удалили — исчезла."""
    write(game, "transform.Position.X += Speed * time.Delta;")
    build(game)
    give_mover(game, Speed=0.0)
    play(game)
    wait(lambda: pony_pixel(game.game_view.image) is not None)
    still = pony_pixel(game.game_view.image)
    pause(500)
    assert abs(pony_pixel(game.game_view.image) - still) < 6
    game.doc.patch("x", "scene", pony(game), ["components", "Mover", "Speed"], 1.0)
    pause(900)
    moved = pony_pixel(game.game_view.image)
    assert moved > still + 15
    game.doc.patch("x", "scene", pony(game), ["components", "Mover", "Speed"], 0.0)
    pause(400)
    assert pony_pixel(game.game_view.image) >= moved - 6        # не прыгнула обратно
    game.doc.delete("x", "scene", [pony(game)])
    wait(lambda: pony_pixel(game.game_view.image) is None)
    assert not errors(game), errors(game)


def test_opening_project_runs_no_code(game):
    (game.script.parent / "X.cs").write_text("мусор")
    game.workspace.show_project(game.workspace.project)
    assert not game.play.building and not (game.script.parents[1] / ".pg/bin").exists()


def test_script_names(game):
    folder = game.script.parent
    game.workspace.new_script(folder, "mover")
    assert game.script.exists()
    old = game.script.read_text() + "// моё"
    game.script.write_text(old)
    game.workspace.new_script(folder, "Mover")                  # не затираем
    assert game.script.read_text() == old
    for bad in ("", "два слова", "1x", "a/b", "Пони"):
        game.workspace.new_script(folder, bad)
    assert len(list(folder.iterdir())) == 1 and len(game.told) == 6
    game.workspace.new_script(game.script.parents[1], "Other")  # мимо Scripts — всё равно в Scripts
    assert (folder / "Other.cs").exists()


@built
def test_trigger_raycast_destroy_in_game(game, tmp_path):
    """Пони падает в зону: OnTriggerEnter, луч вниз и удаление видны в игре."""
    win = game
    item = next(entity_id for entity_id, entity in win.doc.data["scene"].items() if entity["name"] == "Pony")
    from pg_editor.core import presets
    zone = presets.create(win.doc, "cube")
    win.doc.patch("x", "scene", zone, ["name"], "Zone")
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Faller.cs").write_text("""
public partial struct Faller : IComponent
{
    public int Seen;

    void Update(ObjectLink self, ref Transform transform, in Time time)
    {
        if (time.Total > 1) transform.Position.X += 2 * time.Delta;
        if (Seen++ == 30) Console.WriteLine("RAY " + (Physics.Raycast(transform.Position + Vector3.UnitY * 9, -Vector3.UnitY, out var hit, 50) ? hit.Object.Name : "нет"));
    }

    void OnTriggerEnter(Contact contact, ObjectLink self) => Console.WriteLine($"ENTER {self.Name} {contact.Other.Name}");

    void OnTriggerExit(Contact contact, ObjectLink self)
    {
        Console.WriteLine($"EXIT {contact.Other.Name}");
        self.Destroy();
    }
}
""")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    win.doc.select("scene", [item])
    for name in ("Faller", "RigidBody"):
        win.inspector.add_component(name)
    win.doc.patch("x", "scene", item, ["components", "RigidBody", "Kinematic"], True)
    win.doc.patch("x", "scene", zone, ["components", "Transform", "Position"], win.doc.data["scene"][item]["components"]["Transform"]["Position"])
    win.doc.patch("x", "scene", zone, ["components", "Transform", "Scale"], [2, 2, 2])
    win.doc.patch("x", "scene", zone, ["components", "Collider", "IsTrigger"], True)
    win.doc.select("scene", [])
    win.doc.patch("x", "scene", zone, ["components", "MeshRenderer", "Color"], "#20a020")
    play(win)
    wait(lambda: any("EXIT Zone" in x for _l, x in win.lines), 20000)
    pause(500)
    heard = [x for _l, x in win.lines]
    assert any("ENTER Pony Zone" in x for x in heard) and any("RAY Pony" in x for x in heard), heard
    assert pony_pixel(win.game_view.image) is None               # исчезла с экрана
    assert not errors(win), errors(win)
    assert item in win.doc.data["scene"]                         # сцена редактора цела


@built
def test_scene_shows_the_live_game_world(game):
    """Её 16.12: «Game в Play Mode живёт отдельно от SceneView». Теперь один мир: пока игра идёт, «Сцена» показывает
    тот же живой мир из камеры редактора (пони едет и там), окно Game — свои кадры; после «Стоп» — снова свой движок."""
    write(game, "transform.Position.X += Speed * time.Delta;")
    build(game)
    give_mover(game, Speed=1.0)
    viewport = game.viewport
    home = viewport.engine
    play(game)
    assert viewport.source.playing and viewport.engine is not home
    game.tabs.setCurrentWidget(game.scene_page)
    shown = []
    viewport.engine.frame.connect(shown.append)
    wait(lambda: len(shown) >= 5 and pony_pixel(viewport.image) is not None, 20000)
    first = pony_pixel(viewport.image)
    pause(1000)
    assert len(shown) > 15                                      # «Сцена» обновляется сама: мир игры движется
    second = pony_pixel(viewport.image)
    assert first and second and second > first + 10, (first, second)
    game.play.toggle()
    assert not viewport.source.playing and viewport.engine is home
    assert not errors(game), errors(game)


def test_edits_while_playing_are_undone_when_play_stops(game):
    """Её 19.12: выделила несколько связей Edge, поменяла во время игры — после выхода значения остались.
    Теперь сцена после «Играть» — как до неё; Ctrl+Z возвращает правки из игры; удалённое и созданное в игре — тоже."""
    from pg_editor.core import presets
    ids = []
    for _ in range(2):
        game.doc.select("scene", [])
        ids.append(presets.create(game.doc, "edge"))
    before = {item_id: game.doc.data["scene"][item_id] for item_id in ids}
    play(game)
    assert game.play.playing
    game.doc.select("scene", ids)
    game.inspector.edits.patch(ids, ("components", "Edge", "Width"), 20.0)       # как поле «Свойств» при нескольких выделенных
    assert all(game.doc.data["scene"][item_id]["components"]["Edge"]["Width"] == 20.0 for item_id in ids)
    game.doc.delete("x", "scene", [pony(game)])
    made = presets.create(game.doc, "cube")
    game.play.stop()
    scene = game.doc.data["scene"]
    assert all(scene[item_id] == before[item_id] for item_id in ids)
    assert pony(game) in scene and made not in scene
    game.doc.undo.undo()                                     # «Отменить правки из игры» можно отменить
    assert all(game.doc.data["scene"][item_id]["components"]["Edge"]["Width"] == 20.0 for item_id in ids)
    game.doc.undo.redo()
    # без игры правки остаются, как были
    game.doc.patch("x", "scene", ids[0], ["components", "Edge", "Width"], 9.0)
    assert game.doc.data["scene"][ids[0]]["components"]["Edge"]["Width"] == 9.0

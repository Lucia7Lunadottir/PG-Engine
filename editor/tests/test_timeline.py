"""Timeline в игре: Director, дорожки и API кода (engine/src/PG.EditorHost/Timeline, engine/src/PG.Core/Timeline)."""
import json

from PyQt6.QtGui import QColor

from pg_editor.core import presets
from test_engine import built, wait                              # noqa: F401
from test_play import errors, game, play                         # noqa: F401

WATCH = """
public partial struct Watch : IComponent
{
    int n;

    void Update(ObjectLink self, in Transform transform)
    {
        n++;
        if (n == 30 || n == 200) Console.WriteLine($"AT {n} {transform.Position.Y:0.0} {self.Director.IsPlaying} {self.Director.Time > 0}".Replace(',', '.'));
    }

    public void Ring(string word) => Console.WriteLine("SIGNAL " + word);
}
"""


def cut(box):
    return {"format": 1, "length": 30, "tracks": [
        {"id": "move", "type": "Tween", "target": box, "clips": [{"start": .5, "length": 1, "ease": "OutBack", "to": {"position": [0, 5, 0]}}]},
        {"id": "say", "type": "Text", "clips": [{"start": 0, "length": 30, "speaker": "Пони", "text": "Привет"}]},
        {"id": "ring", "type": "Signal", "signals": [{"time": 1, "target": box, "method": "Watch.Ring", "argument": "dong"}]},
    ]}


def bottom_white(win):
    image = win.game_view.image
    height, width = image.height(), image.width()
    return sum(1 for x in range(0, width, 2) for y in range(int(height * .75), height, 2) if min(QColor(image.pixel(x, y)).getRgb()[:3]) > 235)


@built
def test_director_plays_tween_subtitles_and_signals(game, tmp_path):     # noqa: F811
    win, doc = game, game.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Watch.cs").write_text(WATCH)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    box = presets.create(doc, "cube")
    win.inspector.add_component("Watch")
    (tmp_path / "Cut.pgtimeline").write_text(json.dumps(cut(box)))
    win.inspector.add_component("Director")
    doc.patch("x", "scene", box, ["components", "Director", "Timeline"], "Cut.pgtimeline")
    play(win)
    wait(lambda: any(text.startswith("AT 200") for _l, text in win.lines), 30000)
    said = [text for _l, text in win.lines]
    early = next(text for text in said if text.startswith("AT 30"))
    late = next(text for text in said if text.startswith("AT 200"))
    assert early.split()[3:] == ["True", "True"], early                 # идёт сам (PlayOnAwake), время бежит
    assert float(late.split()[2]) > 4.5 and late.split()[3] == "True", late     # куб приехал наверх, Timeline ещё идёт
    assert said.count("SIGNAL dong") == 1, said
    assert bottom_white(win) > 10 and not errors(win), errors(win)      # субтитры внизу (окно игры невысокое: белых точек немного)


REMOTE = """
public partial struct Remote : IComponent
{
    int n;

    void Update(ObjectLink self)
    {
        n++;
        if (n == 20) self.Director.Pause();
        if (n == 60) Console.WriteLine($"PAUSED {self.Director.IsPlaying} {self.Director.Time < 1}");
        if (n == 61) self.Director.Time = 3;
        if (n == 80) Console.WriteLine($"SOUGHT {self.Director.Time >= 3}");
    }
}
"""


def brightness(win):
    image = win.game_view.image
    return sum(QColor(image.pixel(x, y)).lightness() for x in range(0, image.width(), 8) for y in range(0, image.height(), 8))


@built
def test_activation_property_and_control_from_code(game, tmp_path):        # noqa: F811
    win, doc = game, game.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Remote.cs").write_text(REMOTE)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    sun = next(entity_id for entity_id, entity in doc.data["scene"].items() if "Light" in entity["components"])
    ball = presets.create(doc, "sphere")
    holder = presets.create(doc, "empty")
    win.inspector.add_component("Remote")
    win.inspector.add_component("Director")
    (tmp_path / "Dark.pgtimeline").write_text(json.dumps({"format": 1, "length": 10, "tracks": [
        {"id": "dim", "type": "Property", "target": sun, "field": "Light.Intensity", "keys": [{"time": 0, "value": 0, "ease": "Step"}]},
        {"id": "hide", "type": "Activation", "target": ball, "clips": [{"start": 5, "length": 1}]}]}))
    doc.patch("x", "scene", holder, ["components", "Director", "Timeline"], "Dark.pgtimeline")
    play(win)
    wait(lambda: any(text.startswith("SOUGHT") for _l, text in win.lines), 30000)
    said = [text for _l, text in win.lines]
    assert "PAUSED False True" in said and "SOUGHT True" in said, said[-6:]
    dark = brightness(win)
    win.play.stop()
    doc.patch("x", "scene", holder, ["components", "Director", "Timeline"], "")
    play(win)
    wait(lambda: any(text.startswith("SOUGHT") for _l, text in win.lines[len(said):]), 30000)
    assert brightness(win) > dark * 1.1 and not errors(win), (dark, brightness(win), errors(win))      # с Timeline солнце погашено


SPY = """
public partial struct Spy : IComponent
{
    int n;

    void Update(ObjectLink self, in Transform transform)
    {
        n++;
        if (n % 20 == 0) Console.WriteLine($"CHILD {transform.Position.X:0.00}".Replace(',', '.'));
    }
}
"""


@built
def test_timeline_clip_moves_children_of_its_object(game, tmp_path):     # noqa: F811
    """ROADMAP: Timeline — движение детей в клипе родителя. Клип куба везёт его ребёнка Lamp по X от 0 до 4, как у Animator."""
    win, doc = game, game.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Spy.cs").write_text(SPY)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    box = presets.create(doc, "cube")
    lamp = presets.create(doc, "cube")
    doc.edit("x", "scene", {lamp: {**doc.copy("scene", lamp), "parent": box, "name": "Lamp"}})
    doc.select("scene", [lamp])
    win.inspector.add_component("Spy")
    (tmp_path / "Animations").mkdir(exist_ok=True)
    (tmp_path / "Animations/carry.pganim").write_text(json.dumps({"length": 2.0, "loop": False, "tracks": [
        {"kind": "Position", "target": "Lamp", "keys": [[0, [0, 0, 0]], [2, [4, 0, 0]]]}]}))
    (tmp_path / "Cut.pgtimeline").write_text(json.dumps({"format": 1, "length": 10, "tracks": [
        {"id": "a", "type": "Animation", "target": box, "clips": [{"start": 0, "length": 2, "clip": "Animations/carry.pganim", "loop": False}]}]}))
    doc.select("scene", [box])
    win.inspector.add_component("Director")
    doc.patch("x", "scene", box, ["components", "Director", "Timeline"], "Cut.pgtimeline")
    doc.select("scene", [])
    play(win)
    wait(lambda: any(text.startswith("CHILD ") and float(text.split()[1]) > 3 for _l, text in win.lines), 20000)
    xs = [float(text.split()[1]) for _l, text in win.lines if text.startswith("CHILD ")]
    assert any(.5 < x < 3.5 for x in xs), xs                              # ехал, а не прыгнул
    assert not errors(win), errors(win)
    win.play.stop()


@built
def test_logic_nodes_play_a_timeline(game, tmp_path):     # noqa: F811
    """Её 12.12: «Timeline я не смогла запустить через ноды» — узлов не было. PlayTimeline без провода к Target — этот же объект."""
    win, doc = game, game.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Watch.cs").write_text(WATCH)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    box = presets.create(doc, "cube")
    win.inspector.add_component("Watch")
    (tmp_path / "Cut.pgtimeline").write_text(json.dumps(cut(box)))
    win.inspector.add_component("Director")
    doc.patch("x", "scene", box, ["components", "Director", "Timeline"], "Cut.pgtimeline")
    doc.patch("x", "scene", box, ["components", "Director", "PlayOnAwake"], False)          # сам не начинает
    graph = {"s": {"type": "OnStart", "x": 0, "y": 0, "values": {}}, "p": {"type": "PlayTimeline", "x": 0, "y": 0, "values": {}},
             "l": {"type": "Log", "x": 0, "y": 0, "values": {}}, "len": {"type": "TimelineLength", "x": 0, "y": 0, "values": {}},
             "1": {"type": "link", "from": ["s", "Do"], "to": ["p", "Do"]}, "2": {"type": "link", "from": ["p", "Then"], "to": ["l", "Do"]},
             "3": {"type": "link", "from": ["len", "Length"], "to": ["l", "Text"]}}
    (tmp_path / "Starter.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Starter.pglogic")
    page = win.links.logic.page
    win.links.logic.build()
    wait(lambda: "Starter" in page.status, 90000)
    doc.select("scene", [box])
    win.inspector.show_section("scene")
    win.inspector.add_component("Starter")
    play(win)
    wait(lambda: any(text.startswith("AT 200") for _l, text in win.lines), 30000)
    late = next(text for _l, text in win.lines if text.startswith("AT 200"))
    assert float(late.split()[2]) > 4.5 and late.split()[3] == "True", late     # запустила «Логика», куб приехал
    assert not errors(win), errors(win)


@built
def test_play_timeline_node_puts_another_timeline(game, tmp_path):     # noqa: F811
    """Её 14.12: «для PlayTimeline возможность поставить другой Timeline». У Director свой Quiet (пустой),
    узел ставит Cut: в игре играет Cut — куб едет вверх, сигнал звучит."""
    win, doc = game, game.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Watch.cs").write_text(WATCH)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    box = presets.create(doc, "cube")
    win.inspector.add_component("Watch")
    (tmp_path / "Cut.pgtimeline").write_text(json.dumps(cut(box)))
    (tmp_path / "Quiet.pgtimeline").write_text(json.dumps({"format": 1, "length": 30, "tracks": []}))
    win.inspector.add_component("Director")
    doc.patch("x", "scene", box, ["components", "Director", "Timeline"], "Quiet.pgtimeline")
    doc.patch("x", "scene", box, ["components", "Director", "PlayOnAwake"], False)
    graph = {"s": {"type": "OnStart", "x": 0, "y": 0, "values": {}},
             "p": {"type": "PlayTimeline", "x": 0, "y": 0, "values": {"Timeline": "Cut.pgtimeline"}},
             "1": {"type": "link", "from": ["s", "Do"], "to": ["p", "Do"]}}
    (tmp_path / "Switcher.pglogic").write_text(json.dumps({"format": 1, "nodes": graph}))
    win.links.logic.actions.open(tmp_path / "Switcher.pglogic")
    page = win.links.logic.page
    win.links.logic.build()
    wait(lambda: "Switcher" in page.status, 90000)
    doc.select("scene", [box])
    win.inspector.show_section("scene")
    win.inspector.add_component("Switcher")
    play(win)
    wait(lambda: any(text.startswith("AT 200") for _l, text in win.lines), 30000)
    late = next(text for _l, text in win.lines if text.startswith("AT 200"))
    assert float(late.split()[2]) > 4.5, late                          # Cut двигает куб, Quiet — нет
    assert any(text.strip() == "SIGNAL dong" for _l, text in win.lines)
    assert not errors(win), errors(win)


INTRO = """
public partial struct Intro : IComponent
{
    public TimelineLink Cutscene;

    void Start(ObjectLink self) => self.Director.Play(Cutscene);
}
"""


@built
def test_script_plays_a_timeline_asset_field(game, tmp_path):     # noqa: F811
    """Её правило 14.12: ассет — ссылкой. Поле скрипта TimelineLink — выбор файла .pgtimeline в «Свойствах»;
    self.Director.Play(Cutscene) ставит его вместо своего Timeline и играет."""
    from pg_editor.core import schema
    win, doc = game, game.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Watch.cs").write_text(WATCH)
    (tmp_path / "Scripts/Intro.cs").write_text(INTRO)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    field = next(field for field in schema.COMPONENTS["Intro"] if field.name == "Cutscene")
    assert (field.kind, list(field.options)) == ("file", ["pgtimeline"])
    box = presets.create(doc, "cube")
    win.inspector.add_component("Watch")
    win.inspector.add_component("Intro")
    (tmp_path / "Cut.pgtimeline").write_text(json.dumps(cut(box)))
    (tmp_path / "Quiet.pgtimeline").write_text(json.dumps({"format": 1, "length": 30, "tracks": []}))
    win.inspector.add_component("Director")
    doc.patch("x", "scene", box, ["components", "Director", "Timeline"], "Quiet.pgtimeline")
    doc.patch("x", "scene", box, ["components", "Director", "PlayOnAwake"], False)
    doc.patch("x", "scene", box, ["components", "Intro", "Cutscene"], "Cut.pgtimeline")
    play(win)
    wait(lambda: any(text.startswith("AT 200") for _l, text in win.lines), 30000)
    late = next(text for _l, text in win.lines if text.startswith("AT 200"))
    assert float(late.split()[2]) > 4.5, late
    assert not errors(win), errors(win)


WALK_AFTER = """
public partial struct WalkAfter : IComponent
{
    bool started;
    bool ended;
    int after;

    void Update(ObjectLink self, ref Transform transform)
    {
        if (self.Director.IsPlaying)
        {
            started = true;
            return;
        }
        if (!started) return;                       // Timeline ещё не начался
        if (!ended)
        {
            ended = true;
            Console.WriteLine($"ENDED {transform.Position.Y:0.0}".Replace(',', '.'));
        }
        transform.Position.X += 0.1f;               // «игрок пошёл»: после конца Timeline объектом снова управляет код
        after++;
        if (after == 30) Console.WriteLine($"WALKED {transform.Position.X:0.0} {transform.Position.Y:0.0}".Replace(',', '.'));
    }
}
"""


@built
def test_object_is_free_after_the_timeline_ends(game, tmp_path):     # noqa: F811
    """Её 14.12: «Timeline блокирует движение персонажа после конца». Director без настроек: доиграл — отпустил объект,
    объект остаётся там, куда его привёл Timeline, и снова слушается кода."""
    win, doc = game, game.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/WalkAfter.cs").write_text(WALK_AFTER)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    box = presets.create(doc, "cube")
    win.inspector.add_component("WalkAfter")
    short = {"format": 1, "length": 1, "tracks": [
        {"id": "move", "type": "Tween", "target": box, "clips": [{"start": 0, "length": .5, "to": {"position": [0, 5, 0]}}]}]}
    (tmp_path / "Short.pgtimeline").write_text(json.dumps(short))
    win.inspector.add_component("Director")
    doc.patch("x", "scene", box, ["components", "Director", "Timeline"], "Short.pgtimeline")
    assert "Wrap" not in doc.data["scene"][box]["components"]["Director"] or doc.data["scene"][box]["components"]["Director"]["Wrap"] == "None"
    play(win)
    wait(lambda: any(text.startswith("WALKED") for _l, text in win.lines), 30000)
    said = [text for _l, text in win.lines]
    ended = next(text for text in said if text.startswith("ENDED"))
    walked = next(text for text in said if text.startswith("WALKED"))
    assert float(ended.split()[1]) > 4.5, ended                          # остался там, куда привёл Timeline
    assert float(walked.split()[1]) > 2.5 and float(walked.split()[2]) > 4.5, walked     # пошёл сам; назад не отбросило
    assert not errors(win), errors(win)


NESTED_WATCH = """
public partial struct NestedWatch : IComponent
{
    public ObjectLink Box;
    public ObjectLink Ball;
    int n;

    void Update(ObjectLink self)
    {
        n++;
        if (n % 20 != 0) return;
        float box = Box.Position.Y, ball = Ball.Position.X;
        Console.WriteLine($"T {self.Director.Time:0.00} BOX {box:0.0} BALL {ball:0.0} {self.Director.IsPlaying}".Replace(',', '.'));
    }
}
"""


@built
def test_timeline_plays_other_timelines_inside(game, tmp_path):     # noqa: F811
    """Её 14.12: «другие Timeline нельзя положить из других Director». Дорожка «Вложенный Timeline»: клип с файлом Timeline
    играет его внутри; клип без файла — Timeline из Director объекта дорожки. Время вложенного — от начала клипа."""
    win, doc = game, game.doc
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/NestedWatch.cs").write_text(NESTED_WATCH)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    box = presets.create(doc, "cube")
    ball = presets.create(doc, "sphere")
    stage = presets.create(doc, "empty")                          # у него свой Director, сам он не играет
    win.inspector.add_component("Director")
    doc.patch("x", "scene", stage, ["components", "Director", "Timeline"], "Roll.pgtimeline")
    doc.patch("x", "scene", stage, ["components", "Director", "PlayOnAwake"], False)
    main = presets.create(doc, "empty")
    win.inspector.add_component("Director")
    doc.patch("x", "scene", main, ["components", "Director", "Timeline"], "Main.pgtimeline")
    win.inspector.add_component("NestedWatch")
    doc.patch("x", "scene", main, ["components", "NestedWatch", "Box"], box)
    doc.patch("x", "scene", main, ["components", "NestedWatch", "Ball"], ball)
    lift = {"format": 1, "length": 1, "tracks": [{"id": "up", "type": "Tween", "target": box, "clips": [{"start": 0, "length": 1, "ease": "Linear", "to": {"position": [0, 4, 0]}}]}]}
    roll = {"format": 1, "length": 1, "tracks": [{"id": "side", "type": "Tween", "target": ball, "clips": [{"start": 0, "length": 1, "ease": "Linear", "to": {"position": [6, 0, 0]}}]}]}
    outer = {"format": 1, "length": 4, "tracks": [
        {"id": "file", "type": "Timeline", "clips": [{"start": 1, "length": 1, "timeline": "Lift.pgtimeline"}]},          # файлом
        {"id": "from", "type": "Timeline", "target": stage, "clips": [{"start": 2.5, "length": 1}]}]}                       # из Director объекта
    for name, data in (("Lift", lift), ("Roll", roll), ("Main", outer)):
        (tmp_path / f"{name}.pgtimeline").write_text(json.dumps(data))
    play(win)
    wait(lambda: any(text.startswith("T") and text.endswith("False") and float(text.split()[3]) > 3 for _l, text in win.lines), 40000)
    rows = [text.split() for _l, text in win.lines if text.startswith("T ")]
    seen = [(float(row[1]), float(row[3]), float(row[5])) for row in rows if row[6] == "True"]
    assert all(box_y < .2 and ball_x < .2 for time, box_y, ball_x in seen if time < .9), seen          # до клипов оба стоят
    assert any(1.3 < time < 1.9 and .8 < box_y < 3.8 for time, box_y, _b in seen), seen                 # куб едет вверх, пока идёт клип
    assert all(box_y > 3.7 for time, box_y, _b in seen if time > 2.1), seen                             # и остаётся наверху
    assert all(ball_x < .2 for time, _y, ball_x in seen if time < 2.4), seen                            # шар ждёт своего клипа
    assert any(2.8 < time < 3.4 and 1 < ball_x < 5.8 for time, _y, ball_x in seen), seen               # Timeline из чужого Director
    done = rows[-1]
    assert float(done[3]) > 3.7 and float(done[5]) > 5.7, done                                          # оба доехали
    assert not errors(win), errors(win)

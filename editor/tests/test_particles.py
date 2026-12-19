"""Частицы: компонент ParticleSystem."""
import pytest
from PyQt6.QtCore import QPointF
from PyQt6.QtGui import QVector3D

from pg_editor.core import presets
from pg_editor.scene.camera import OrbitCamera
from test_assets import png
from test_engine import built, is_red, real, shoot, wait         # noqa: F401
from test_play import errors, game, pause, play                  # noqa: F401

RED = {"Rate": 3000, "Lifetime": 3, "Shape": "Sphere", "Radius": 1.5, "Speed": 0, "StartSize": .6, "MaxParticles": 9000, "SizeOverLife": [[0, 1]], "Colors": [[0, "#ff0000", 1]]}


def scene(engine, folder, **values):
    item = presets.make(engine.doc, "particles")
    item["components"]["ParticleSystem"].update(RED | values)
    engine.project = str(folder)
    engine.doc.reset({"scene": {"p": item}})


def on_ground(image):
    """Красное в полосе, где источник над землёй касается её (камера игры по умолчанию)."""
    return sum(is_red(image, QPointF(x, y)) for x in range(0, image.width(), 2) for y in range(int(image.height() * .54), int(image.height() * .62), 2))


def reds(image):
    return sum(is_red(image, QPointF(x, y)) for x in range(0, image.width(), 4) for y in range(0, image.height(), 4))


@built
@pytest.mark.parametrize("blend", ["Additive", "Transparent"])
@pytest.mark.parametrize("shape", ["Cone", "Sphere", "Hemisphere", "Box", "Circle", "Disk", "Edge"])
@pytest.mark.parametrize("simulation", ["CPU", "GPU"])
def test_seen_and_gone(real, tmp_path, blend, shape, simulation):    # noqa: F811
    scene(real, tmp_path, Blend=blend, Shape=shape, Simulation=simulation)
    shoot(real, OrbitCamera())
    pause(700)
    assert reds(shoot(real, OrbitCamera(), 12)) > (10 if shape == "Edge" else 40)
    real.doc.edit("x", "scene", {"p": None})
    assert reds(shoot(real, OrbitCamera(), 3)) == 0


@built
def test_dark_smoke_darkens_and_is_round(real, tmp_path):        # noqa: F811
    """Одна большая чёрная частица: в середине темно, а в углу её квадрата — небо, как было."""
    scene(real, tmp_path, Emission="Burst", Loop=False, Count=1, Lifetime=30, LifetimeSpread=0, Radius=0, StartSize=6, SizeSpread=0, Colors=[[0, "#000000", 1]], Simulation="GPU", Blend="Transparent")
    camera = OrbitCamera()
    camera.target = QVector3D(0, 0, 0)
    shoot(real, camera)
    for _ in range(40):
        pause(100)
        image = shoot(real, camera, 1)
    sky, middle = image.pixelColor(5, 5).lightness(), image.pixelColor(200, 150).lightness()
    assert middle < sky * .5, (middle, sky)
    changed = [image.pixelColor(x, 150).lightness() < sky - 12 for x in range(400)]
    wide = sum(changed)
    assert 20 < wide < 390 and not any(image.pixelColor(200 + int(cosine * wide * .46), 150 + int(sine * wide * .46)).lightness() < sky - 40 for cosine in (-1, 1) for sine in (-1, 1))


@built
@pytest.mark.parametrize("simulation", ["CPU", "GPU"])
def test_particles_light_the_floor(real, tmp_path, simulation):  # noqa: F811
    """Красные частицы над полом: пол в стороне от них краснеет, только если велено светить."""
    def floor():
        shoot(real, OrbitCamera())
        pause(600)
        color = shoot(real, OrbitCamera(), 12).pixelColor(200, 260)
        return color.red() - color.green()
    scene(real, tmp_path, Simulation=simulation, Radius=.3, StartSize=.4)
    plane = presets.make(real.doc, "plane")
    real.doc.edit("x", "scene", {"f": plane})
    real.doc.patch("x", "scene", "p", ["components", "Transform", "Position"], [0, 1.5, 0])
    assert abs(floor()) < 12
    real.doc.patch("x", "scene", "p", ["components", "ParticleSystem", "LightRange"], 10)     # пол в стороне — свет должен достать
    real.doc.patch("x", "scene", "p", ["components", "ParticleSystem", "CastLight"], True)
    assert floor() > 25


@built
@pytest.mark.parametrize("behind", [False, True])
def test_near_transparent_covers_the_far_one(real, tmp_path, behind):    # noqa: F811
    """Линия частиц вдоль взгляда, за жизнь краснеют: у ближнего конца красные — картинка красная, у дальнего — синяя."""
    # рождаются в одном месте и летят по оси Y объекта: от камеры или к ней
    scene(real, tmp_path, Shape="Cone", Angle=0, Radius=0, Rate=60, Speed=3, SpeedSpread=0, Lifetime=2, LifetimeSpread=0, StartSize=2.5, SizeSpread=0, Blend="Transparent",
          Colors=[[0, "#0000ff", 1], [.5, "#0000ff", 1], [.5, "#ff0000", 1], [1, "#ff0000", 1]])
    camera = OrbitCamera()
    camera.look_from("front")
    eye = camera.position() - camera.target
    real.doc.patch("x", "scene", "p", ["components", "Transform", "Rotation"], [90.0 if (eye.z() > 0) != behind else -90.0, 0.0, 0.0])
    real.doc.patch("x", "scene", "p", ["components", "Transform", "Position"], [camera.target.x(), camera.target.y(), camera.target.z()])
    shoot(real, camera)
    for _ in range(60):
        pause(50)
        image = shoot(real, camera, 1)
    color = image.pixelColor(200, 150)
    assert (color.red() > color.blue()) != behind, color.name()


@built
def test_burst_ends(real, tmp_path):                             # noqa: F811
    scene(real, tmp_path, Emission="Burst", Count=2000, Loop=False, Lifetime=1.5, LifetimeSpread=0)
    shoot(real, OrbitCamera())
    seen = max(reds(shoot(real, OrbitCamera(), 1)) for _ in range(12) if pause(100) is None)
    for _ in range(25):
        pause(100)
        image = shoot(real, OrbitCamera(), 1)
    assert seen > 40 and reds(image) == 0


@built
def test_odd_values_are_harmless(real, tmp_path):                # noqa: F811
    png(tmp_path / "a.png", (255, 255, 255))
    for values in ({"Rate": 1e9, "Lifetime": 1e9}, {"Rate": 0}, {"Rate": -5, "Lifetime": -1}, {"Emission": "Burst", "Count": 0, "Duration": 0}, {"Texture": "a.png"}, {"Texture": "no.png", "Shape": "?", "Speed": "x"}, {"Render": "Mesh", "Model": "no.glb"}, {"Simulation": "GPU", "Rate": 1e9, "Lifetime": 1e9}, {"Colors": 5, "SizeOverLife": "x"}):
        scene(real, tmp_path, **values)
        assert not shoot(real, OrbitCamera(), 2).isNull()


@built
def test_follow_a_moving_source_in_game(game):                   # noqa: F811
    win = game
    item = presets.create(win.doc, "particles")
    win.doc.patch("x", "scene", item, ["components", "ParticleSystem"], {**win.doc.data["scene"][item]["components"]["ParticleSystem"], **RED})
    play(win)
    wait(lambda: reds(win.game_view.image) > 20, 15000)
    assert not errors(win), errors(win)


@built
@pytest.mark.parametrize("render", ["Billboard", "Stretched", "Horizontal", "Mesh"])
def test_every_look_is_drawn(real, tmp_path, render):            # noqa: F811
    scene(real, tmp_path, Render=render, Speed=2)
    shoot(real, OrbitCamera())
    pause(700)
    assert reds(shoot(real, OrbitCamera(), 12)) > 40


@built
@pytest.mark.parametrize("simulation", ["CPU", "GPU"])
def test_trails_are_seen_without_particles_themselves(real, tmp_path, simulation):    # noqa: F811
    """Сами частицы крошечные, след широкий."""
    def seen(**values):
        scene(real, tmp_path, Rate=300, Speed=4, StartSize=.01, Blend="Transparent", Simulation=simulation, **values)
        for _ in range(12):
            image = shoot(real, OrbitCamera(), 1)
            pause(100)
        return reds(image)
    assert seen() < 25 and seen(Trails=True, TrailWidth=20, TrailTime=1) > 60


@built
@pytest.mark.parametrize("simulation", ["CPU", "GPU"])
def test_wind_blows_particles_away(real, tmp_path, simulation):   # noqa: F811
    """Шар частиц на месте; сильный ветер уносит их из кадра — остаются только только что родившиеся."""
    def seen(**values):
        scene(real, tmp_path, Simulation=simulation, Lifetime=6, **values)
        shoot(real, OrbitCamera())
        pause(1500)
        return reds(shoot(real, OrbitCamera(), 12))
    calm, windy = seen(), seen(Wind=[60.0, 0.0, 0.0])
    assert calm > 40 and windy < calm * .7, (calm, windy)


@built
@pytest.mark.parametrize("simulation", ["CPU", "GPU"])
def test_frames_of_picture_change(real, tmp_path, simulation):               # noqa: F811
    """Картинка из двух половин: красной и зелёной. С двумя кадрами молодая частица вся красная, старая — вся зелёная."""
    from PyQt6.QtGui import QColor, QImage
    picture = QImage(64, 32, QImage.Format.Format_RGBA8888)
    picture.fill(QColor("#ff0000"))
    for x in range(32, 64):
        for y in range(32):
            picture.setPixelColor(x, y, QColor("#00ff00"))
    picture.save(str(tmp_path / "two.png"))
    scene(real, tmp_path, Emission="Burst", Count=1, Loop=False, Lifetime=3, LifetimeSpread=0, Radius=0, StartSize=4, SizeSpread=0, RandomRotation=False, Colors=[[0, "#ffffff", 1]], Texture="two.png", TilesX=2, Blend="Transparent", Simulation=simulation)
    camera, seen = OrbitCamera(), []
    camera.target = QVector3D(0, 0, 0)
    for _ in range(35):
        pause(80)
        color = shoot(real, camera, 1).pixelColor(200, 150)
        seen.append("r" if color.red() > color.green() + 60 else "g" if color.green() > color.red() + 60 else "-")
    assert "r" in seen and "g" in seen and seen.index("r") < seen.index("g") and "r" not in seen[seen.index("g"):], "".join(seen)


@built
def test_code_fires_particles_and_they_lie_on_floor(game):       # noqa: F811
    win, doc = game, game.doc
    for pony_id in [entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] == "Pony"]:
        doc.edit("x", "scene", {pony_id: None})
    item = presets.create(doc, "particles")
    doc.patch("x", "scene", item, ["components", "ParticleSystem"], {**doc.data["scene"][item]["components"]["ParticleSystem"], **RED, "PlayOnAwake": False, "Lifetime": 20, "Gravity": 9.8, "Collision": True, "Bounce": 0, "StartSize": .3})
    doc.patch("x", "scene", item, ["components", "Transform", "Position"], [0.0, 2.0, 0.0])
    (win.script.parent).mkdir(exist_ok=True)
    (win.script.parent / "Fire.cs").write_text("""public partial struct Fire : IComponent { public ObjectLink Sparks; int n; void Update(in Transform t) { if (++n == 120) Particles.Emit(Sparks, 400); if (n == 60 || n == 400) Console.WriteLine("AT " + n); } }""")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    cube = presets.create(doc, "cube")
    doc.patch("x", "scene", cube, ["components", "Transform", "Position"], [0.0, -50.0, 0.0])
    win.inspector.add_component("Fire")
    doc.patch("x", "scene", cube, ["components", "Fire", "Sparks"], item)
    play(win)
    wait(lambda: any(x == "AT 60" for _l, x in win.lines), 20000)
    assert reds(win.game_view.image) == 0
    wait(lambda: any(x == "AT 400" for _l, x in win.lines), 30000)
    assert reds(win.game_view.image) > 15 and not errors(win), errors(win)


@built
def test_gpu_snow_lies_on_the_ground(game):                      # noqa: F811
    """Снег на видеокарте падает на землю игры: с ударами копится на ней, без — проваливается, видны только летящие."""
    win, doc = game, game.doc
    for pony_id in [entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] == "Pony"]:
        doc.edit("x", "scene", {pony_id: None})
    item = presets.create(doc, "particles")
    doc.patch("x", "scene", item, ["components", "ParticleSystem"], {**doc.data["scene"][item]["components"]["ParticleSystem"], **RED, "Simulation": "GPU", "Rate": 2000, "Lifetime": 20, "Gravity": 9.8, "Collision": False, "Bounce": 0, "LifeLoss": 0, "StartSize": .3, "Radius": 1})
    doc.patch("x", "scene", item, ["components", "Transform", "Position"], [0.0, 3.0, 0.0])
    play(win)
    wait(lambda: win.game_view.image is not None, 30000)
    pause(3000)
    falling = on_ground(win.game_view.image)
    doc.patch("x", "scene", item, ["components", "ParticleSystem", "Collision"], True)
    pause(3000)
    lying = on_ground(win.game_view.image)
    assert lying > falling * 3, (falling, lying)
    assert not errors(win), errors(win)


def test_old_particles_are_upgraded():
    from pg_editor.core import migrations
    new = migrations.upgrade("ParticleSystem", {"StartColor": "#ff0000", "EndColor": "#0000ff", "StartSize": .2, "EndSize": .4, "Rate": 5000, "Lifetime": 2})
    assert new["Simulation"] == "GPU" and new["SizeOverLife"][-1] == [1.0, 2.0] and new["Colors"][1][1] == "#ff0000" and "StartColor" not in new
    assert migrations.upgrade("ParticleSystem", new) == new


@built
@pytest.mark.parametrize("simulation", ["CPU", "GPU"])
def test_play_on_awake_off_waits_for_play_and_stop_lets_them_fade(game, simulation):       # noqa: F811
    """Её 15.12: «самое главное, чего нет у частиц на GPU, — галочки Play On Awake». Галочка была, но движок слушал её
    только у частиц на процессоре; Play и Stop из кода на GPU тоже не работали. Теперь одинаково: снята — ждёт Play,
    Stop — новых нет, старые долетают."""
    win, doc = game, game.doc
    for pony_id in [entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] == "Pony"]:
        doc.edit("x", "scene", {pony_id: None})
    item = presets.create(doc, "particles")
    doc.patch("x", "scene", item, ["components", "ParticleSystem"], {**doc.data["scene"][item]["components"]["ParticleSystem"], **RED, "PlayOnAwake": False, "Lifetime": 1, "LifetimeSpread": 0, "Simulation": simulation})
    doc.patch("x", "scene", item, ["components", "Transform", "Position"], [0.0, 2.0, 0.0])
    (win.script.parent).mkdir(exist_ok=True)
    (win.script.parent / "Fire.cs").write_text("""public partial struct Fire : IComponent { public ObjectLink Sparks; int n;
        void Update(in Transform t) { n++; if (n == 120) Particles.Play(Sparks); if (n == 260) Particles.Stop(Sparks);
        if (n == 100 || n == 250 || n == 262 || n == 420) Console.WriteLine("AT " + n); } }""")
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    cube = presets.create(doc, "cube")
    doc.patch("x", "scene", cube, ["components", "Transform", "Position"], [0.0, -50.0, 0.0])
    win.inspector.add_component("Fire")
    doc.patch("x", "scene", cube, ["components", "Fire", "Sparks"], item)
    play(win)
    at = lambda number: any(x == f"AT {number}" for _l, x in win.lines)     # noqa: E731
    wait(lambda: at(100), 20000)
    assert reds(win.game_view.image) == 0                         # галочка снята: сами не начали
    wait(lambda: at(250), 30000)
    assert reds(win.game_view.image) > 20                         # Play — пошли
    wait(lambda: at(262), 30000)
    pause(60)
    assert reds(win.game_view.image) > 20                         # Stop: те, что летели, ещё летят
    wait(lambda: at(420), 30000)
    wait(lambda: reds(win.game_view.image) == 0, 15000)           # а новых нет: долетели и кончились
    assert not errors(win), errors(win)


def test_play_on_awake_is_shown_for_gpu_too():
    """Её 15.12: «нет галочки на GPU» — поле было спрятано правилом «только CPU», хотя движок его уже слушает."""
    from pg_editor.core import schema
    fields = {field.name: field for field in schema.COMPONENTS["ParticleSystem"]}
    gpu = {"Simulation": "GPU"}
    assert schema.visible(fields["PlayOnAwake"], gpu)
    assert not schema.visible(fields["Trails"], gpu) and schema.visible(fields["Trails"], {"Simulation": "CPU"})      # следы на GPU пока не умеют — спрятаны честно


@built
@pytest.mark.parametrize("simulation", ["CPU", "GPU"])
@pytest.mark.parametrize("director_plays", [False, True])
def test_particles_under_a_timeline_track_follow_play_on_awake(game, tmp_path, simulation, director_plays):       # noqa: F811
    """Её 15.12: «Play On Awake не работает при запуске». Её сцена: частицы — цель дорожки Particles в Timeline.
    Director не начал (его Play On Awake снят) — частицы со снятой галочкой молчат. Director идёт — частицы идут только
    внутри клипа дорожки."""
    import json
    win, doc = game, game.doc
    for pony_id in [entity_id for entity_id, entity in doc.data["scene"].items() if entity["name"] == "Pony"]:
        doc.edit("x", "scene", {pony_id: None})
    item = presets.create(doc, "particles")
    doc.patch("x", "scene", item, ["components", "ParticleSystem"], {**doc.data["scene"][item]["components"]["ParticleSystem"], **RED, "PlayOnAwake": False, "Lifetime": 1, "LifetimeSpread": 0, "Simulation": simulation})
    doc.patch("x", "scene", item, ["components", "Transform", "Position"], [0.0, 2.0, 0.0])
    (tmp_path / "Start.pgtimeline").write_text(json.dumps({"format": 1, "length": 0, "tracks": [
        {"id": "p", "type": "Particles", "target": item, "clips": [{"start": 1.5, "length": 2}]}]}))
    holder = presets.create(doc, "empty")
    win.inspector.add_component("Director")
    doc.patch("x", "scene", holder, ["components", "Director"], {**doc.data["scene"][holder]["components"]["Director"], "Timeline": "Start.pgtimeline", "PlayOnAwake": director_plays})
    play(win)
    pause(1000)                                                   # до клипа: в любом случае пусто
    assert reds(win.game_view.image) == 0
    if director_plays:
        wait(lambda: reds(win.game_view.image) > 20, 15000)       # клип начался — частицы пошли
        wait(lambda: reds(win.game_view.image) == 0, 15000)       # клип кончился — долетели и стихли
    else:
        pause(3000)
        assert reds(win.game_view.image) == 0                     # Timeline не запущен: галочка снята — молчат
    assert not errors(win), errors(win)


@built
@pytest.mark.parametrize("simulation", ["CPU", "GPU"])
def test_in_the_editor_scene_play_on_awake_off_plays_only_while_selected(real, tmp_path, simulation):      # noqa: F811
    """Её 15.12: «запуск программы запускает частицы, а не PlayMode». В «Сцене» редактора источник со снятой Play On Awake
    молчит; выделила его — играет (чтобы настраивать), сняла выделение — стихает. С галочкой — играет всегда
    (test_seen_and_gone)."""
    scene(real, tmp_path, Simulation=simulation, PlayOnAwake=False, Lifetime=1, LifetimeSpread=0)
    shoot(real, OrbitCamera())
    pause(700)
    assert reds(shoot(real, OrbitCamera(), 12)) == 0              # программа запустилась — частицы молчат
    real.doc.select("scene", ["p"])
    pause(700)
    assert reds(shoot(real, OrbitCamera(), 12)) > 40              # выделена — играет
    real.doc.select("scene", [])
    wait(lambda: reds(shoot(real, OrbitCamera(), 3)) == 0, 20000)       # те, что летели, долетают (живут секунду) — и снова тихо
    real.doc.select("scene", ["p"])                               # выделила ещё раз — снова играет
    wait(lambda: reds(shoot(real, OrbitCamera(), 3)) > 40, 20000)

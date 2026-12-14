"""Скрипты: Update внутри компонента, ползунки, заголовки, ссылки."""
from pg_editor.core import schema
from test_engine import built, wait
from test_play import build, errors, game, pause, play, pony_pixel        # noqa: F401
from helpers import pony

CODE = """
public enum Mood { Calm, Angry }

public partial struct Chaser : IComponent
{
    [Header("Погоня")]
    [Range(0, 10), Tooltip("Метров в секунду")]
    public float Speed = 4f;
    public Mood Mood = Mood.Angry;
    public string Nick = "Пони";
    [Asset("png", "jpg")] public string Picture;
    public ObjectLink Target;
    [HideInInspector] public float Secret;

    void Update(ref Transform transform, in Time time)
    {
        if (!Target.Exists || Mood == Mood.Calm) return;
        var way = Target.Position - transform.Position;
        if (way.Length() > 0.1f) transform.Position += Vector3.Normalize(way) * Speed * time.Delta;
        Secret += time.Delta;
    }
}
"""


def field(win, name):
    return next(e for p, e in win.inspector.editors if p[-1] == name)


def test_names_are_readable():
    assert [schema.label(n) for n in ("WalkSpeed", "FieldOfView", "Mass", "HDRColor", "X2Speed")] == ["Walk Speed", "Field Of View", "Mass", "HDR Color", "X2 Speed"]


@built
def test_unity_style_component_works_whole_way(game, tmp_path):          # noqa: F811
    win = game
    (tmp_path / "Scripts/Chaser.cs").write_text(CODE)
    build(win)
    assert not errors(win), errors(win)
    assert [(f.name, f.kind) for f in schema.COMPONENTS["Chaser"]] == [("Погоня", "header"), ("Speed", "float"), ("Mood", "enum"), ("Nick", "str"), ("Picture", "file"), ("Target", "entity")]
    hero = pony(win)
    win.doc.select("scene", [hero])
    win.inspector.add_component("Chaser")
    values = win.doc.data["scene"][hero]["components"]["Chaser"]
    assert values == {"Speed": 4.0, "Mood": "Angry", "Nick": "Пони", "Picture": "", "Target": ""}
    assert field(win, "Speed").slider and field(win, "Speed").box.maximum() == 10
    field(win, "Speed").slider.setValue(500)
    assert win.doc.data["scene"][hero]["components"]["Chaser"]["Speed"] == 5.0
    from PyQt6.QtWidgets import QLabel
    from pg_editor.core import presets
    goal = presets.create(win.doc, "empty")
    win.doc.patch("x", "scene", goal, ["components", "Transform", "Position"], [3, .5, 0])
    win.doc.patch("x", "scene", hero, ["components", "Chaser", "Target"], goal)
    play(win)
    wait(lambda: pony_pixel(win.game_view.image) is not None)
    pause(2000)
    assert pony_pixel(win.game_view.image) > win.game_view.image.width() * .55       # догнала цель справа
    assert not errors(win), errors(win)


def test_script_is_shown_in_inspector(game, tmp_path):           # noqa: F811
    from pg_editor.widgets.code_view import CodeView
    (tmp_path / "Scripts/Chaser.cs").write_text(CODE)
    game.files.picked.emit(str(tmp_path / "Scripts/Chaser.cs"))
    assert "Chaser" in game.inspector.findChild(CodeView).toPlainText()
    game.doc.select("scene", [pony(game)])                       # выделили объект — снова его свойства
    assert game.inspector.cards


@built
def test_broken_scripts_warn_that_fields_may_be_old(game, tmp_path):     # noqa: F811
    """Её 14.12: поле SceneLink было строкой — скрипты просто не собирались, а «Свойства» молча показывали старое.
    Теперь наверху плашка; починили скрипт — плашка ушла."""
    from PyQt6.QtWidgets import QLabel
    from pg_editor.core import presets
    win = game
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    script = tmp_path / "Scripts/Portal.cs"
    script.write_text("public partial struct Portal : IComponent { public SceneLink Next; }")
    build(win)
    box = presets.create(win.doc, "cube")
    win.inspector.add_component("Portal")
    stale = "Скрипты не собрались"
    assert not any(stale in label.text() for label in win.inspector.findChildren(QLabel))
    script.write_text("public partial struct Portal : IComponent { public SceneLink Next; void Start() { Scenes.Load(\"x\"); } }")
    build(win)
    win.doc.select("scene", [])
    win.doc.select("scene", [box])
    assert any(stale in label.text() for label in win.inspector.findChildren(QLabel) if label.isVisibleTo(win.inspector))
    script.write_text("public partial struct Portal : IComponent { public SceneLink Next; }")
    build(win)
    win.doc.select("scene", [])
    win.doc.select("scene", [box])
    assert not any(stale in label.text() for label in win.inspector.findChildren(QLabel) if label.isVisibleTo(win.inspector))

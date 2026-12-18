"""Ассеты — ссылками, не текстом (её правило 14.12): TimelineLink, SceneLink, AudioClipLink, VideoLink, PrefabLink —
один вид (IAssetLink). Поле скрипта — выбор файла, вызов из события — выбор файла, в «Логике» — тип переменной и вход узла."""
from pg_editor.core import asset_kinds, schema
from pg_editor.core.logic import choices as logic_choices
from pg_editor.widgets.event_field import argument_field
from test_engine import built, wait
from test_play import errors, game  # noqa: F401

MOVER = """
public partial struct Mover : IComponent
{
    public SceneLink Next;
    public AudioClipLink Hit;
    public VideoLink Intro;
    public TimelineLink Cut;
    public MaterialAssetLink Gold;
    public TextureLink Icon;
    public ModelLink Body;
    public FontLink Title;

    public void Go(SceneLink scene) => Scenes.Load(scene);
}
"""


def test_every_asset_kind_comes_from_the_engine():
    """Виды ассетов пишет сборка движка: каждый — ссылка C# и свои файлы."""
    assert {"asset:Scene", "asset:AudioClip", "asset:Video", "asset:Timeline", "asset:Prefab", "asset:MaterialAsset", "asset:Texture",
            "asset:Model", "asset:Font", "asset:Vfx", "asset:AnimatorController", "asset:UiPage"} <= set(asset_kinds.KINDS)
    assert asset_kinds.link("asset:Scene") == "global::PG.SceneLink" and asset_kinds.KINDS["asset:Scene"]["files"] == ["pgscene"]
    assert {"Scene", "AudioClip", "Video", "Timeline", "Prefab", "MaterialAsset"} <= set(logic_choices.SOURCES["types"]())


def test_event_calls_take_assets_not_text():
    """«Перейти на сцену» и «показать ролик» из события — выбор файла, а не строка."""
    assert schema.CALLS["Object"]["LoadScene"] == "asset:Scene" and schema.CALLS["Object"]["PlayVideo"] == "asset:Video"
    scene = argument_field("asset:Scene")
    assert (scene.kind, scene.options) == ("file", ("pgscene",))
    assert argument_field("str").kind == "str"


def test_scene_nodes_take_a_scene_asset():
    """LoadScene, AddScene, UnloadScene — методы C# со SceneLink: на узле выбор сцены, вход — кружок ассета."""
    for name in ("LoadScene", "AddScene", "UnloadScene"):
        spec = schema.LOGIC_SPECS[name]
        assert spec["in"]["Scene"] == "asset:Scene" and spec["fields"]["Scene"]["options"] == ["pgscene"], name


@built
def test_script_asset_fields_and_methods(game, tmp_path):     # noqa: F811
    """Поля-ассеты скрипта — выбор файлов своих расширений; метод со SceneLink — в событии выбор сцены."""
    win = game
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Mover.cs").write_text(MOVER)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    assert not errors(win), errors(win)
    fields = {field.name: field for field in schema.COMPONENTS["Mover"]}
    assert {name: (field.kind, list(field.options)) for name, field in fields.items()} == {
        "Next": ("file", ["pgscene"]), "Hit": ("file", ["wav", "mp3", "ogg", "flac"]),
        "Intro": ("file", ["mp4", "webm", "mkv", "mov", "ogv"]), "Cut": ("file", ["pgtimeline"]),
        "Gold": ("file", ["pgmat"]), "Icon": ("file", ["png", "jpg", "jpeg", "bmp", "tga"]), "Body": ("file", ["glb", "gltf"]),
        "Title": ("file", ["ttf", "otf"])}
    assert schema.CALLS["Mover"]["Go"] == "asset:Scene"


def test_builtin_file_fields_are_asset_links():
    """Поля-файлы встроенных компонентов — ссылки на ассеты, а в «Свойствах» всё тот же выбор файла."""
    fields = {field.name: field for field in schema.COMPONENTS["MeshRenderer"]}
    assert (fields["Model"].kind, fields["Model"].options) == ("file", ["glb", "gltf"])
    sky = {field.name: field for field in schema.COMPONENTS["Sky"]}
    assert sky["Panorama"].options == ["hdr", "png", "jpg", "jpeg"]           # своё [Asset] уже списка TextureLink

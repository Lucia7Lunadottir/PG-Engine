"""Переход по сценам в настоящей игре."""
from pg_editor.core import presets
from pg_editor.core.document import Document
from helpers import pony
from test_engine import built, wait
from test_play import errors, game, play  # noqa: F401
from test_resident import red_box

SCRIPT = """
public partial struct Traveler : IComponent
{
    [HideInInspector] public int Step;
    static SceneLoad? Coming;
    static int Next;

    static string At(float x) => Physics.Raycast(new Vector3(x, 50, 0), -Vector3.UnitY, out var hit, 100) && hit.Point.Y > .4f ? "1" : "0";
    static void Say(string what) => Console.WriteLine($"STEP {what} {At(50)}{At(60)}{At(70)} {string.Join(",", Scenes.Loaded)}");

    void Update(ObjectLink self)
    {
        Step++;
        switch (Step)
        {
            case 5: Say("start"); self.DontDestroyOnLoad(); Scenes.Load(new SceneLink("Extra"), LoadSceneMode.Additive); break;
            case 10: Say("added"); Scenes.Load(new SceneLink("Extra"), LoadSceneMode.Additive); Scenes.Load(new SceneLink("Нет такой")); break;
            case 15: Say("again"); Scenes.Unload(new SceneLink("Extra")); break;
            case 20: Say("removed"); Coming = Scenes.LoadAsync(new SceneLink("Level2")); Coming!.AllowSceneActivation = false; break;
            case 60: Say($"waiting {Coming!.IsDone} {Coming!.Progress > .85f}"); Coming!.AllowSceneActivation = true; break;
            case 70: Say($"second {Coming!.IsDone} {Coming!.Failed}"); Scenes.Restart(); break;
            case 80: Say("restarted"); Scenes.Load(new SceneLink("Main")); break;
            case 90: Say("home"); break;
            case 500: Say("end"); break;
        }
        if (Step is > 100 and < 480 && Step % 8 == 0) Scenes.Load(new SceneLink(++Next % 2 == 0 ? "Main" : "Level2"));      // туда-сюда много раз
    }
}
"""


def cube(doc, x, model=""):
    item = presets.make(doc, "cube")
    item["components"]["Transform"]["Position"] = [x, 0, 0]
    item["components"]["MeshRenderer"]["Model"] = model
    return item


@built
def test_scenes(game, tmp_path):        # noqa: F811
    win = game
    red_box(tmp_path / "Box.gltf")
    for name, x in (("Level2", 60), ("Extra", 70)):
        doc = Document()
        doc.reset({"scene": {f"{name}{step}": cube(doc, x + step * 500, "Box.gltf" if step else "") for step in range(150)}})
        doc.save(tmp_path / f"Scenes/{name}.pgscene")
    win.doc.edit("x", "scene", {"home": cube(win.doc, 50)})      # в файл не сохранено
    (tmp_path / "Scripts").mkdir(exist_ok=True)
    (tmp_path / "Scripts/Traveler.cs").write_text(SCRIPT)
    win.play.build()
    wait(lambda: not win.play.building, 60000)
    win.doc.select("scene", [pony(win)])
    win.inspector.add_component("Traveler")
    play(win)
    wait(lambda: any("STEP end" in x for _l, x in win.lines), 60000)
    said = [x.split("STEP ")[1] for _l, x in win.lines if "STEP " in x]
    assert said == ["start 100 Main", "added 101 Main,Extra", "again 101 Main,Extra", "removed 100 Main", "waiting False True 100 Main",
                    "second True False 010 Level2", "restarted 010 Level2", "home 100 Main", said[-1]], said
    assert said[-1] in ("end 100 Main", "end 010 Level2")
    assert [x for x in errors(win)] and all("Нет такой сцены" in str(x) for x in errors(win)), errors(win)
    count = len(win.lines)
    win.doc.patch("x", "scene", "home", ["components", "Transform", "Position"], [50, 5, 0])     # игра уже в другой сцене: правка её не роняет
    wait(lambda: win.game_view.image is not None)
    assert not any("rror" in x for _l, x in win.lines[count:])

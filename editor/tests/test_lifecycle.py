"""Awake, OnEnable, Start, OnDisable, OnDestroy и корутины в компонентах — в настоящей игре."""
from pathlib import Path

from helpers import pony
from test_engine import built, wait
from test_play import build, errors, game, pause, play         # noqa: F401

LIFE = """using System.Collections;
using PG;

public partial struct Life : IComponent
{
    public int Frames;

    void Awake(ObjectLink self) => System.Console.WriteLine("LIFE awake " + self.Name);
    void OnEnable() => System.Console.WriteLine("LIFE enable");
    void Start(ObjectLink self, ref Transform transform)
    {
        System.Console.WriteLine("LIFE start " + Frames);
        self.StartCoroutine(Ticks(self));
    }
    void Update() { if (Frames++ == 0) System.Console.WriteLine("LIFE update"); }
    void OnDisable() => System.Console.WriteLine("LIFE disable");
    void OnDestroy() => System.Console.WriteLine("LIFE destroy");

    static IEnumerator Ticks(ObjectLink self)
    {
        for (int n = 1; n <= 3; n++)
        {
            System.Console.WriteLine("LIFE tick " + n);
            yield return new WaitForSeconds(0.1f);
        }
        yield return Nested();
        self.Destroy();
        yield return null;
        System.Console.WriteLine("LIFE after destroy");          // не должно напечататься: объект удалён — корутина кончилась
    }

    static IEnumerator Nested()
    {
        System.Console.WriteLine("LIFE nested");
        yield return new WaitUntil(() => true);
    }
}
"""


@built
def test_life_methods_and_coroutines(game):
    scripts = Path(game.workspace.project) / "Scripts"
    scripts.mkdir(exist_ok=True)
    (scripts / "Life.cs").write_text(LIFE, encoding="utf-8")
    build(game)
    assert not errors(game), errors(game)
    game.doc.select("scene", [pony(game)])
    game.inspector.add_component("Life")
    play(game)

    def heard():                    # строки игры приходят в «Консоль» (game.lines)
        return [text[5:] for _level, text in game.lines if text.startswith("LIFE ")]
    wait(lambda: "destroy" in heard(), 20000)
    pause(300)
    heard = heard()
    order = [line.split()[0] for line in heard]
    assert order.index("awake") < order.index("enable") < order.index("start") < order.index("update"), heard
    assert "start 0" in heard                                       # Start — до первого Update
    assert [line for line in heard if line.startswith("tick")] == ["tick 1", "tick 2", "tick 3"]
    assert order.index("nested") < order.index("disable") < order.index("destroy"), heard
    assert "after destroy" not in heard
    assert not errors(game), errors(game)

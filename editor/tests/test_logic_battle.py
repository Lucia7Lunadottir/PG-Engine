"""«Логика» в бою (её 11.12, «Логика» до production, пункт 7): маленький пошаговый уровень целиком на графах, не по кусочкам.

Доска 6×6, камень, две пони и волк. У всех одна логика Fighter — 30 узлов: свой метод Nearest (ближайший враг —
возвращает объект, ForEach по ObjectsWithTag), свой метод Approach (клетка рядом с врагом из ReachableCells), путь по
сетке (цена клеток — PathCost, болото обходят), Walk, удар — InRange и CallOn чужой логики (её метод Hit возвращает, сколько здоровья осталось), павший исчезает.
Ход — по инициативе. Игра идёт сама, пока одна сторона не победит."""
import json

from pg_editor.core import presets
from test_engine import built, wait
from test_play import errors, game, play                         # noqa: F401
from test_prefabs import project  # noqa: F401
from test_logic_code import node, wire


class Graph(dict):
    """Граф короче: узел — n("id", "Type", поля), провод — w("откуда.выход", "куда.вход")."""

    def n(self, item, kind, **values):
        self[item] = node(kind, **values)

    def w(self, source, target):
        (a, out), (b, into) = source.split("."), target.split(".")
        self[f"w{len(self)}"] = wire(a, out, b, into)


def fighter():
    g = Graph()
    for name, kind, extra in (("HP", "float", {"Float": 5}), ("Power", "float", {"Float": 2}), ("Foes", "Text", {"Text": ""}),
                              ("Best", "Object", {}), ("BestSteps", "float", {"Float": 0}), ("Spot", "Vector3", {}),
                              ("SpotSteps", "float", {"Float": 0}), ("Target", "Object", {})):
        g.n(f"v{name}", "Variable", Name=name, Type=kind, **extra)
    g.n("me", "Self")
    g.n("far", "Float", Value=1000)
    # Nearest() → Object: ближайший по клеткам из тех, у кого метка Foes
    g.n("near", "Method", Name="Nearest", Returns="Object")
    g.n("nreset", "SetVariable", Name="BestSteps")
    g.n("foes", "ObjectsWithTag")
    g.n("each", "ForEach")
    g.n("nsteps", "GridSteps")
    g.n("nless", "Compare", Op="<")
    g.n("nif", "Branch")
    g.n("nkeep", "SetVariable", Name="BestSteps")
    g.n("nbest", "SetVariable", Name="Best")
    g.n("nret", "Return")
    for s, t in (("near.Do", "nreset.Do"), ("far.Value", "nreset.Value"), ("nreset.Then", "each.Do"), ("vFoes.Value", "foes.Tag"),
                 ("foes.Value", "each.Array"), ("each.Body", "nif.Do"), ("me.Value", "nsteps.A"), ("each.Item", "nsteps.B"),
                 ("nsteps.Value", "nless.A"), ("vBestSteps.Value", "nless.B"), ("nless.Result", "nif.If"), ("nif.True", "nkeep.Do"),
                 ("nsteps.Value", "nkeep.Value"), ("nkeep.Then", "nbest.Do"), ("each.Item", "nbest.Value"), ("each.Completed", "nret.Do"),
                 ("vBest.Value", "nret.Value")):
        g.w(s, t)
    # Approach(Who): клетка, куда можно дойти, ближе всех к Who → Spot
    g.n("app", "Method", Name="Approach", Params=[{"Name": "Who", "Type": "Object"}])
    g.n("areset", "SetVariable", Name="SpotSteps")
    g.n("ahere", "SetVariable", Name="Spot")
    g.n("pos", "Position")
    g.n("cells", "ReachableCells")
    g.n("left", "MovesLeft")
    g.n("aeach", "ForEach")
    g.n("asteps", "GridSteps")
    g.n("aless", "Compare", Op="<")
    g.n("aif", "Branch")
    g.n("akeep", "SetVariable", Name="SpotSteps")
    g.n("aspot", "SetVariable", Name="Spot")
    g.n("whopos", "ObjectPosition")
    for s, t in (("app.Do", "areset.Do"), ("far.Value", "areset.Value"), ("areset.Then", "ahere.Do"), ("pos.Value", "ahere.Value"),
                 ("ahere.Then", "aeach.Do"), ("me.Value", "cells.From"), ("me.Value", "left.Target"), ("left.Value", "cells.Steps"),
                 ("me.Value", "cells.Who"), ("cells.Value", "aeach.Array"), ("aeach.Body", "aif.Do"), ("app.Who", "whopos.Target"),
                 ("aeach.Item", "asteps.A"), ("whopos.Value", "asteps.B"), ("asteps.Value", "aless.A"), ("vSpotSteps.Value", "aless.B"),
                 ("aless.Result", "aif.If"), ("aif.True", "akeep.Do"), ("asteps.Value", "akeep.Value"), ("akeep.Then", "aspot.Do"),
                 ("aeach.Item", "aspot.Value")):
        g.w(s, t)
    # Hit(Amount) → float: здоровье минус удар; пала — исчезает
    g.n("hit", "Method", Name="Hit", Returns="float", Params=[{"Name": "Amount", "Type": "float"}])
    g.n("minus", "Subtract")
    g.n("hset", "SetVariable", Name="HP")
    g.n("dead", "Compare", Op="<=", B=0)
    g.n("hif", "Branch")
    g.n("myname", "ObjectName")
    g.n("fell", "Add")
    g.n("fellword", "Text", Value=" пала")
    g.n("hlog", "Log")
    g.n("gone", "Destroy")
    g.n("hret", "Return")
    g.n("hret2", "Return")
    for s, t in (("hit.Do", "hset.Do"), ("vHP.Value", "minus.A"), ("hit.Amount", "minus.B"), ("minus.Result", "hset.Value"),
                 ("hset.Then", "hif.Do"), ("vHP.Value", "dead.A"), ("dead.Result", "hif.If"), ("hif.True", "hlog.Do"),
                 ("me.Value", "myname.Target"), ("myname.Value", "fell.A"), ("fellword.Value", "fell.B"), ("fell.Result", "hlog.Text"),
                 ("hlog.Then", "gone.Do"), ("me.Value", "gone.Target"), ("gone.Then", "hret.Do"), ("vHP.Value", "hret.Value"),
                 ("hif.False", "hret2.Do"), ("vHP.Value", "hret2.Value")):
        g.w(s, t)
    # ход: враг есть? рядом — бить, нет — подойти и, если дошла, бить; врагов нет — победа
    g.n("turn", "OnTurnStart")
    g.n("find", "Call", Name="Nearest")
    g.n("tset", "SetVariable", Name="Target")
    g.n("alive", "Exists")
    g.n("tif", "Branch")
    g.n("won", "Log", Text="ПОБЕДА")
    g.n("dist", "InRange", Range=1)
    g.n("tpos", "ObjectPosition")
    g.n("cif", "Branch")
    g.n("go", "Call", Name="Approach")
    g.n("path", "GridPath")
    g.n("plen", "PathCost")
    g.n("pay", "SpendMoves")
    g.n("walk", "Walk", Speed=30)
    g.n("dist2", "InRange", Range=1)
    g.n("cif2", "Branch")
    g.n("swing", "SpendAction", Count=1)
    g.n("strike", "CallOn", Logic="Fighter", Method="Hit")
    g.n("left_hp", "Add")
    g.n("hpword", "Text", Value="осталось ")
    g.n("slog", "Log")
    g.n("end", "EndTurn")
    g.n("end2", "EndTurn")
    for s, t in (("turn.Do", "find.Do"), ("find.Then", "tset.Do"), ("find.Result", "tset.Value"), ("tset.Then", "tif.Do"),
                 ("vTarget.Value", "alive.Target"), ("alive.Result", "tif.If"), ("tif.False", "won.Do"), ("tif.True", "cif.Do"),
                 ("vTarget.Value", "tpos.Target"), ("me.Value", "dist.From"), ("tpos.Value", "dist.To"), ("dist.Result", "cif.If"), ("cif.True", "swing.Do"), ("cif.False", "go.Do"), ("vTarget.Value", "go.Who"),
                 ("go.Then", "pay.Do"), ("me.Value", "path.From"), ("vSpot.Value", "path.To"), ("me.Value", "path.Who"),
                 ("me.Value", "plen.From"), ("vSpot.Value", "plen.To"), ("me.Value", "plen.Who"), ("plen.Value", "pay.Count"), ("me.Value", "pay.Target"), ("pay.True", "walk.Do"),
                 ("path.Value", "walk.Path"), ("pay.False", "end2.Do"), ("walk.Completed", "cif2.Do"), ("me.Value", "dist2.From"),
                 ("tpos.Value", "dist2.To"), ("dist2.Result", "cif2.If"), ("cif2.True", "swing.Do"),
                 ("cif2.False", "end2.Do"), ("me.Value", "swing.Target"), ("swing.True", "strike.Do"), ("vTarget.Value", "strike.Target"),
                 ("vPower.Value", "strike.Amount"), ("strike.Then", "slog.Do"), ("hpword.Value", "left_hp.A"), ("strike.Result", "left_hp.B"),
                 ("left_hp.Result", "slog.Text"), ("slog.Then", "end.Do"), ("swing.False", "end2.Do")):
        g.w(s, t)
    return g


@built
def test_small_turn_based_level_entirely_in_logic(game, tmp_path):        # noqa: F811
    win = game
    page = win.links.logic.page
    (tmp_path / "Fighter.pglogic").write_text(json.dumps({"format": 1, "nodes": fighter()}))
    win.links.logic.actions.open(tmp_path / "Fighter.pglogic")       # граф закрыт — CallOn всё равно знает метод Hit
    page.button.click()
    wait(lambda: "Fighter" in page.status.text(), 90000)
    assert not errors(win), errors(win)
    strike = next(i for i, n in page.editor.nodes().items() if n["type"] == "CallOn")
    inputs, outputs = page.editor.edits.ports(strike)
    assert list(inputs) == ["Do", "Target", "Amount"] and "Result" in outputs

    def put(name, place, parts, tags=()):
        item = presets.create(win.doc, "cube")
        win.doc.patch("x", "scene", item, ["name"], name)
        win.doc.patch("x", "scene", item, ["components", "Transform", "Position"], place)
        win.doc.patch("x", "scene", item, ["components", "Collider", "IsTrigger"], True)        # кубы не толкают друг друга
        if tags:
            win.doc.patch("x", "scene", item, ["tags"], list(tags))
        for part, values in parts.items():
            win.doc.patch("x", "scene", item, ["components", part], values)

    put("Board", [0, -5, 0], {"GridMap": {"Width": 6, "Height": 6},
                              "TurnManager": {"Teams": [{"Value": "Ponies"}, {"Value": "Wolves"}], "Order": "Initiative"}})
    put("Rock", [2.5, 0.5, 2.5], {"GridBlocker": {}})
    put("Swamp", [3.5, 0.5, 3.5], {"GridCost": {"Cost": 3}})                       # болото: путь его обходит
    pony = {"Foes": "Wolves", "HP": 5, "Power": 2}
    put("Rose", [0.5, 0.5, 0.5], {"TurnUnit": {"Team": "Ponies", "Initiative": 12, "Moves": 3}, "Fighter": pony}, ["Ponies"])
    put("Mint", [1.5, 0.5, 0.5], {"TurnUnit": {"Team": "Ponies", "Initiative": 11, "Moves": 3}, "Fighter": pony}, ["Ponies"])
    put("Wolf", [5.5, 0.5, 5.5], {"TurnUnit": {"Team": "Wolves", "Initiative": 10, "Moves": 3}, "Fighter": {"Foes": "Ponies", "HP": 3, "Power": 3}}, ["Wolves"])
    play(win)
    wait(lambda: any(x.strip() == "ПОБЕДА" for _l, x in win.lines), 60000)
    said = [x.strip() for _l, x in win.lines]
    assert "Wolf пала" in said, said[-20:]                             # две пони против волка: 3 здоровья, удары по 2
    assert any(s.startswith("осталось ") for s in said), said[-20:]    # результат Hit вернулся через CallOn
    assert not errors(win), errors(win)
    win.play.stop()

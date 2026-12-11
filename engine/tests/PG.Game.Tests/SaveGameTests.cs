using System.Numerics;
using System.Text.Json;
using Xunit;

namespace PG.Game.Tests;

public partial struct Health : IComponent
{
    public float Value;
    public Mood Feeling;
    public ObjectLink[] Foes = [];
    [HideInInspector] public Dictionary<string, float> Scores = [];
    private ObjectLink lastHit;
    private int hits;

    public readonly ObjectLink LastHit => lastHit;
    public readonly int Hits => hits;

    public void Hit(ObjectLink by)
    {
        (lastHit, hits, Value) = (by, hits + 1, Value - 1);
        Feeling = Mood.Angry;
    }
}

public enum Mood { Calm, Angry }

/// <summary>Её 11.12: «сохранение партии» — SaveGame.Save / Load.</summary>
[Collection("Speed")]
public class SaveGameTests
{
    [Fact]
    public void LoadBringsBackPlacesFieldsTurnsAndRemovesTheFallen()
    {
        string folder = Path.Combine(Path.GetTempPath(), "pg-save-" + Guid.NewGuid().ToString("N"));
        Prefs.Open(Path.Combine(folder, "prefs.json"));
        try
        {
            var code = new GameCode();
            TurnComponents.AddTo(code);
            using var world = World.Current = new World(GameCode.Load(typeof(SaveGameTests).Assembly, code));
            void Put(string id, string json) => world.Put(id, PG.Core.EntityRecord.Parse(JsonDocument.Parse(json).RootElement));
            Put("manager", """{"components":{"Transform":{},"TurnManager":{"Teams":[{"Value":"A"},{"Value":"B"}]}}}""");
            Put("rose", """{"components":{"Transform":{"Position":[1,0,0]},"TurnUnit":{"Team":"A","Actions":2},"Health":{"Value":5}}}""");
            Put("wolf", """{"components":{"Transform":{"Position":[4,0,0]},"TurnUnit":{"Team":"B"},"Health":{"Value":3}}}""");
            world.Step(.1f);
            var (rose, wolf) = (new ObjectLink(world.Find("rose")!.Value), new ObjectLink(world.Find("wolf")!.Value));
            var h = rose.Get<Health>();
            h.Hit(wolf);
            (h.Foes, h.Scores) = ([wolf], new() { ["gold"] = 3 });
            rose.Set(h);
            Assert.True(SaveGame.Save("slot1"));
            Assert.True(SaveGame.Has("slot1") && !SaveGame.Has("other"));

            Assert.True(Turns.Spend(rose, 2));                                  // после сохранения: потратила ход,
            rose.Entity.GetComponent<Transform>().Position = new Vector3(9, 0, 9);  // ушла,
            h = rose.Get<Health>();
            h.Hit(rose);
            (h.Foes, h.Scores) = ([], new() { ["gold"] = 99 });
            rose.Set(h);
            Put("ghost", """{"components":{"Transform":{},"Health":{"Value":1}}}""");     // появился новый
            Assert.True(SaveGame.Load("slot1"));
            world.Step(.1f);

            Assert.Equal(new Vector3(1, 0, 0), rose.Entity.GetComponent<Transform>().Position);
            var back = rose.Get<Health>();
            Assert.Equal((4f, 1, Mood.Angry), (back.Value, back.Hits, back.Feeling));
            Assert.Equal(wolf.Entity, back.LastHit.Entity);                     // ссылка на объект — тот же объект
            Assert.Equal(wolf.Entity, Assert.Single(back.Foes).Entity);          // массив объектов
            Assert.Equal(3, back.Scores["gold"]);                                // словарь
            Assert.Equal(2, Turns.ActionsLeft(rose));                            // очки хода — как были
            Assert.Null(world.Find("ghost") is { IsNull: false } ? "ghost" : null);    // его при сохранении не было
            Assert.False(SaveGame.Load("other"));
        }
        finally
        {
            Prefs.Open(null);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}

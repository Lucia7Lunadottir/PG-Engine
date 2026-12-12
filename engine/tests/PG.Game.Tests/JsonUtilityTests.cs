using System.Numerics;
using PG;
using Xunit;

namespace PG.Game.Tests;

/// <summary>JsonUtility как в Unity (её 12.12): какие поля пишутся, структуры, перечисления, вложенность, перезапись.</summary>
public class JsonUtilityTests
{
    public enum Mood { Calm, Angry }

    public struct Inner { public float Weight; }

    public struct Stats
    {
        public string Name;
        public int Level;
        public Vector3 Home;
        public Color Mane;
        public Mood Mood;
        public float[] Scores;
        public Inner Bag;
        [SerializeField] private int secret;
        [HideInInspector] public int Hidden;
        [System.NonSerialized] public int Skipped;
        public ObjectLink Friend;
        public int Secret { readonly get => secret; set => secret = value; }
    }

    private static Stats Sample() => new()
    {
        Name = "Пони", Level = 7, Home = new Vector3(1, 2, 3), Mane = new Color(1, .5f, 0, 1), Mood = Mood.Angry,
        Scores = [1, 2], Bag = new Inner { Weight = 4 }, Secret = 9, Hidden = 5, Skipped = 3,
    };

    [Fact]
    public void Writes_public_and_serialize_field_only_like_unity()
    {
        var text = JsonUtility.ToJson(Sample());
        Assert.Contains("\"Name\":\"Пони\"", System.Text.RegularExpressions.Regex.Unescape(text));
        Assert.Contains("\"secret\":9", text);
        Assert.Contains("\"Hidden\":5", text);
        Assert.Contains("\"Mood\":\"Angry\"", text);
        Assert.DoesNotContain("Skipped", text);
        Assert.DoesNotContain("Friend", text);
        Assert.DoesNotContain("\"Secret\"", text);          // свойство — нет, как в Unity
    }

    [Fact]
    public void Round_trip_keeps_everything_written()
    {
        var back = JsonUtility.FromJson<Stats>(JsonUtility.ToJson(Sample(), true));
        Assert.Equal("Пони", back.Name);
        Assert.Equal(7, back.Level);
        Assert.Equal(new Vector3(1, 2, 3), back.Home);
        Assert.Equal(.5f, back.Mane.g);
        Assert.Equal(Mood.Angry, back.Mood);
        Assert.Equal([1f, 2f], back.Scores);
        Assert.Equal(4, back.Bag.Weight);
        Assert.Equal(9, back.Secret);
        Assert.Equal(0, back.Skipped);
    }

    [Fact]
    public void Overwrite_changes_only_given_fields()
    {
        var stats = Sample();
        JsonUtility.FromJsonOverwrite("{\"Level\":8}", ref stats);
        Assert.Equal(8, stats.Level);
        Assert.Equal("Пони", stats.Name);
    }

    [Fact]
    public void Broken_text_gives_empty_value_not_a_crash()
    {
        Assert.Equal(0, JsonUtility.FromJson<Stats>("{не json").Level);
        Assert.Equal(0, JsonUtility.FromJson<Stats>("").Level);
    }
}

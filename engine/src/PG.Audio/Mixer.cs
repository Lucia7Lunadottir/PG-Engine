using System.Text.Json;
using PG.Core;

namespace PG.Sounds;

/// <summary>Группа звуков: громкость и эффекты на всех сразу.</summary>
public sealed record MixGroup(string Name, string Parent)
{
    public float Volume { get; init; } = 1;
    public bool Mute { get; init; }
    public bool Solo { get; init; }

    /// <summary>Фильтры, герцы; 0 — выключен. Lowpass глушит высокое (под водой), Highpass — низкое (по радио).</summary>
    public float Lowpass { get; init; }
    public float Highpass { get; init; }

    public float Echo { get; init; }
    public float EchoTime { get; init; } = .35f;
    public float Chorus { get; init; }
    public float Reverb { get; init; }
    public float RoomSize { get; init; } = .5f;
    public float RoomDamp { get; init; } = .5f;

    /// <summary>Пока звучит эта группа (голос), мы тише на DuckAmount.</summary>
    public string DuckBy { get; init; } = "";
    public float DuckAmount { get; init; } = .5f;

    /// <summary>Слушается зон эха: шаги в пещере — да, музыка и кнопки — нет.</summary>
    public bool Zones { get; init; } = true;

    public static MixGroup Read(JsonElement json)
    {
        var c = new ComponentReader(json);
        return new MixGroup(c.Text("name", ""), c.Text("parent", Mixer.Master))
        {
            Volume = Math.Clamp(c.Float("volume", 1), 0, 2),
            Mute = c.Bool("mute", false),
            Solo = c.Bool("solo", false),
            Lowpass = c.Float("lowpass", 0),
            Highpass = c.Float("highpass", 0),
            Echo = Math.Clamp(c.Float("echo", 0), 0, 1),
            EchoTime = c.Float("echo_time", .35f),
            Chorus = Math.Clamp(c.Float("chorus", 0), 0, 1),
            Reverb = Math.Clamp(c.Float("reverb", 0), 0, 1),
            RoomSize = Math.Clamp(c.Float("room_size", .5f), 0, 1),
            RoomDamp = Math.Clamp(c.Float("room_damp", .5f), 0, 1),
            DuckBy = c.Text("duck_by", ""),
            DuckAmount = Math.Clamp(c.Float("duck_amount", .5f), 0, 1),
            Zones = c.Bool("zones", true),
        };
    }
}

/// <summary>Все группы. Master — главная, остальные сходятся в неё.</summary>
public sealed unsafe class Mixer
{
    public const string Master = "Master", Usual = "Effects";
    private const float DuckFrom = .02f, DuckDown = .12f, DuckUp = .7f, LevelFall = 1.6f;

    /// <summary>Что есть в новом проекте.</summary>
    public static IReadOnlyList<MixGroup> Standard { get; } =
        [new(Master, "") { Zones = false }, new("Music", Master) { Zones = false, DuckBy = "Voice", DuckAmount = .5f }, new(Usual, Master), new("Voice", Master), new("Environment", Master), new("UI", Master) { Zones = false }];

    private sealed class Bus(int number)
    {
        public readonly int Number = number;
        public MixGroup Group = new("", "");
        public float Player = 1, Duck = 1, Level;
    }

    private readonly Dictionary<string, Bus> buses = [];

    /// <summary>Комната, в которой сейчас слушатель: её добавляют зоны.</summary>
    public (float Reverb, float Size, float Lowpass) Room { get; set; }

    /// <summary>Выключить всё: кнопка в окне «Игра».</summary>
    public bool Muted { get; set; }

    public Mixer() => Use(Standard);

    public IEnumerable<string> Names => buses.Keys;

    public int Number(string name) => buses.TryGetValue(name, out var b) ? b.Number : buses.TryGetValue(Usual, out var usual) ? usual.Number : 0;

    /// <summary>Настройки из проекта. Исчезнувшая группа остаётся жить: в ней могут играть звуки.</summary>
    public void Use(IReadOnlyList<MixGroup> groups)
    {
        buses.TryAdd(Master, new Bus(0));
        var left = groups.Where(g => g.Name.Length > 0).ToList();
        for (bool more = true; more && left.Count > 0;)
        {
            more = false;
            foreach (var g in left.ToList())
            {
                if (g.Name != Master && !buses.ContainsKey(g.Parent)) continue;        // сначала родитель
                if (!buses.TryGetValue(g.Name, out var bus))
                {
                    int number = Native.pg_bus_add(buses[g.Parent].Number);
                    if (number >= 0) buses[g.Name] = bus = new Bus(number);
                }
                if (bus is not null) bus.Group = g;
                left.Remove(g);
                more = true;
            }
        }
    }

    /// <summary>Громкость, которую выбрал игрок: умножается на громкость из проекта.</summary>
    public void SetVolume(string group, float volume)
    {
        if (buses.TryGetValue(group, out var b)) b.Player = Math.Clamp(volume, 0, 2);
    }

    public float GetVolume(string group) => buses.TryGetValue(group, out var b) ? b.Player : 1;

    /// <summary>Насколько громко сейчас в группе: для полосок.</summary>
    public float Level(string group) => buses.TryGetValue(group, out var b) ? b.Level : 0;

    public void Step(float delta)
    {
        foreach (var b in buses.Values)
            b.Level = Math.Max(Native.pg_bus_peak(b.Number), b.Level - LevelFall * delta);
        bool solo = buses.Values.Any(b => b.Group.Solo);
        foreach (var (name, b) in buses)
        {
            var g = b.Group;
            bool speaks = g.DuckBy.Length > 0 && Level(g.DuckBy) > DuckFrom;
            float goal = speaks ? 1 - g.DuckAmount : 1;
            b.Duck += (goal - b.Duck) * (1 - MathF.Exp(-delta / (goal < b.Duck ? DuckDown : DuckUp)));
            bool quiet = Muted && name == Master || g.Mute || solo && name != Master && !Chosen(name);
            float reverb = g.Zones ? Math.Max(g.Reverb, Room.Reverb) : g.Reverb, low = g.Zones && Room.Lowpass > 0 ? g.Lowpass > 0 ? Math.Min(g.Lowpass, Room.Lowpass) : Room.Lowpass : g.Lowpass;
            var d = new Native.BusDesc
            {
                Volume = quiet ? 0 : g.Volume * b.Player * b.Duck,
                Lowpass = low,
                Highpass = g.Highpass,
                Echo = g.Echo,
                EchoTime = g.EchoTime,
                Chorus = g.Chorus,
                Reverb = reverb,
                Size = g.Zones && Room.Reverb > g.Reverb ? Room.Size : g.RoomSize,
                Damp = g.RoomDamp,
            };
            Native.pg_bus_set(b.Number, &d);
        }
    }

    /// <summary>Слушают только её: сама, её родители или дети помечены Solo.</summary>
    private bool Chosen(string name)
    {
        bool Above(string from, Func<Bus, bool> fits)
        {
            for (int depth = 0; depth < 64 && from != Master && buses.TryGetValue(from, out var b); depth++, from = b.Group.Parent)
                if (fits(b)) return true;
            return false;
        }
        return Above(name, b => b.Group.Solo) || buses.Any(p => p.Value.Group.Solo && Above(p.Key, b => b == buses[name]));
    }
}

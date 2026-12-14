using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Devices;

namespace PG.EditorHost;

/// <summary>Управление идущей игрой: клавиши из окна редактора, геймпады, кнопки, которые игрок поменял.</summary>
public sealed class PlayInput(Messages messages) : IDisposable
{
    private const string SaveFile = "PlayerControls.json";
    private const int TellEvery = 6;

    private readonly Gamepads gamepads = new();
    private readonly HashSet<string> held = [], fresh = [];     // fresh: нажаты после прошлого кадра, даже если уже отпущены
    private InputActions actions = new();
    private Vector2 move;
    private float wheel;
    private string? save;
    private bool watched;
    private int quiet;

    /// <summary>Начался новый мир; folder — папка проекта.</summary>
    public void Start(InputActions list, string? folder)
    {
        actions = list;
        save = folder is null ? null : Path.Combine(ProjectFolders.Library(folder), SaveFile);
        try
        {
            if (File.Exists(save)) actions.Rebinds.Text = File.ReadAllText(save);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"player controls: {e.Message}");
        }
        actions.Rebinds.Changed += Save;
    }

    private void Save()
    {
        if (save is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(save)!);
            File.WriteAllText(save, actions.Rebinds.Text);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"player controls: {e.Message}");
        }
    }

    /// <summary>pressed — всё, что нажато сейчас; dx, dy, wheel — сколько сдвинулось с прошлого сообщения.</summary>
    public void Hear(JsonElement state)
    {
        bool used = false;
        var now = new HashSet<string>();
        if (state.TryGetProperty("pressed", out var pressed) && pressed.ValueKind == JsonValueKind.Array)
            foreach (var name in pressed.EnumerateArray())
                if (name.GetString() is { } control && (control.StartsWith("Key/", StringComparison.Ordinal) || control.StartsWith("Mouse/", StringComparison.Ordinal)))
                    now.Add(control);
        fresh.UnionWith(now.Except(held));
        used |= now.Count > 0;
        held.Clear();
        held.UnionWith(now);
        var c = new ComponentReader(state);
        var step = new Vector2(c.Float("dx", 0), -c.Float("dy", 0));
        move += step;                   // до кадра может прийти несколько движений
        wheel += c.Float("wheel", 0);
        if (!float.IsNaN(c.Float("x", float.NaN))) pointer = new Vector2(c.Float("x", .5f) * 2 - 1, 1 - c.Float("y", .5f) * 2);       // −1…1 от середины, вверх — плюс
        touching = c.Float("touch", touching ? 1 : 0) > .5f;
        if (touching)
            (finger, swipe) = (new Vector2(c.Float("tx", .5f) * 2 - 1, 1 - c.Float("ty", .5f) * 2), swipe + new Vector2(c.Float("tdx", 0), -c.Float("tdy", 0)));
        if (used || step != default) actions.Now.Device = DeviceKind.Keyboard;
    }

    private Vector2 pointer, finger, swipe;
    private bool touching, wasTouching;

    /// <summary>Мышь над интерфейсом: игре её кнопки не нужны.</summary>
    public bool MouseTaken { get; set; }

    /// <summary>В поле ввода печатают.</summary>
    public bool KeysTaken { get; set; }

    private bool ForGame(string name) => !(MouseTaken && name.StartsWith("Mouse/", StringComparison.Ordinal)) && !(KeysTaken && name.StartsWith("Key/", StringComparison.Ordinal));

    public bool Holds(string control) => held.Contains(control);

    /// <summary>Нажали хоть что-нибудь: клавишу, кнопку мыши или геймпада. Для заставки, пока мир стоит.</summary>
    public bool AnyPressed()
    {
        Begin();
        var pads = actions.Now.Pressed.Where(n => n.StartsWith("Pad/", StringComparison.Ordinal)).ToHashSet();
        bool any = fresh.Count > 0 || pads.Except(padsBefore).Any();      // кнопку держали с самого начала — это не нажатие
        padsBefore = pads;
        End();
        return any;
    }

    private HashSet<string> padsBefore = [];

    /// <summary>Нажали ли что-нибудь в этом кадре — не мешая игре (Begin уже был). Для пропуска ролика.</summary>
    public bool NewPress()
    {
        var pads = actions.Now.Pressed.Where(n => n.StartsWith("Pad/", StringComparison.Ordinal)).ToHashSet();
        bool any = fresh.Count > 0 || pads.Except(padsBefore).Any();
        padsBefore = pads;
        return any;
    }

    /// <summary>Перед кадром.</summary>
    public void Begin()
    {
        var now = actions.Now;
        now.Clear("Key/");
        now.Clear("Mouse/");
        foreach (var name in held)
            if (ForGame(name)) now.Set(name, 1f);
        foreach (var name in fresh)
            if (ForGame(name)) now.Set(name, 1f);
        now.Set("Mouse/Delta", move);
        now.Set("Mouse/Wheel", MouseTaken ? 0 : wheel);
        now.Set("Mouse/Position", pointer);
        now.Set("Touch/Press", touching ? 1f : 0f);
        // Integer, как TouchPhase: 0 — нет, 1 — началось, 2 — двигается, 3 — стоит, 4 — закончилось
        now.Set("Touch/Phase", touching ? !wasTouching ? 1 : swipe != Vector2.Zero ? 2 : 3 : wasTouching ? 4 : 0);
        wasTouching = touching;
        now.Set("Touch/Position", touching ? finger : Vector2.Zero);
        now.Set("Touch/Delta", swipe);
        gamepads.Update(now);
    }

    /// <summary>Кадр всё увидел: мышь стоит, пока не сдвинут снова.</summary>
    public void End()
    {
        fresh.Clear();
        (move, wheel, swipe) = (default, 0, default);
        if (actions.Rumble is { } r) gamepads.Rumble(r.Low, r.High, r.Time);
        actions.Rumble = null;
        if (watched && ++quiet >= TellEvery) Tell();
    }

    public void Watch(bool on) => watched = on;

    private void Tell()
    {
        quiet = 0;
        messages.Send(new
        {
            type = "controls", device = actions.Now.Device.ToString(), maps = actions.Maps, pressed = actions.Now.Pressed,
            values = actions.Names.ToDictionary(n => n, n => new[] { actions.Vector(n).X, actions.Vector(n).Y, actions.Button(n).Held ? 1 : 0 }),
        });
    }

    public void Dispose() => gamepads.Dispose();
}

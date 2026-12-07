using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Devices;

namespace PG.EditorHost;

/// <summary>Управление идущей игрой: клавиши из окна редактора, геймпады, кнопки, которые игрок поменял.</summary>
public sealed class PlayInput(Messages messages) : IDisposable
{
    private const string SaveFile = "PlayerControls.json", Mark = "ProjectSettings/Project.pgproject";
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
        save = folder is null ? null : Path.Combine(Library(folder), SaveFile);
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

    /// <summary>Кэш проекта: рядом с Assets лежит Library, у старых проектов — .pg внутри.</summary>
    private static string Library(string folder) =>
        Path.GetFileName(folder) == "Assets" && Path.GetDirectoryName(folder) is { } root && File.Exists(Path.Combine(root, Mark)) ? Path.Combine(root, "Library") : Path.Combine(folder, ".pg");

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
        if (used || step != default) actions.Now.Device = DeviceKind.Keyboard;
    }

    /// <summary>Перед кадром.</summary>
    public void Begin()
    {
        var now = actions.Now;
        now.Clear("Key/");
        now.Clear("Mouse/");
        foreach (var name in held.Concat(fresh)) now.Set(name, 1f);
        now.Set("Mouse/Delta", move);
        now.Set("Mouse/Wheel", wheel);
        gamepads.Update(now);
    }

    /// <summary>Кадр всё увидел: мышь стоит, пока не сдвинут снова.</summary>
    public void End()
    {
        fresh.Clear();
        (move, wheel) = (default, 0);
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

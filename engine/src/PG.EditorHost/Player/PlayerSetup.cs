using System.Text.Json;
using PG.Core;

namespace PG.EditorHost;

/// <summary>Собранная игра: папка Data рядом с программой. Её делает окно «Сборка» (editor/pg_editor/core/game_build.py).</summary>
public sealed class PlayerSetup
{
    public const string FileName = "Game.json", DataFolder = "Data", PackName = "Game.pgpack", CodeName = "Game.dll", IconName = "Icon.png";

    private readonly GamePack? pack;

    private readonly JsonElement start;

    private PlayerSetup(string data, JsonElement json, GamePack? pack)
    {
        (Data, this.pack) = (data, pack);
        if (pack is not null) GameFiles.Mount(pack, Assets, "Assets/");
        var c = new ComponentReader(json);
        Name = c.Text("name", "Game");
        Width = (int)Math.Clamp(c.Float("width", 1280), 320, 7680);
        Height = (int)Math.Clamp(c.Float("height", 720), 200, 4320);
        Fullscreen = c.Bool("fullscreen", true);
        VSync = c.Bool("vsync", true);
        InBackground = c.Bool("background", false);
        Company = c.Text("company", "");
        Scenes = json.TryGetProperty("scenes", out var scenes) && scenes.ValueKind == JsonValueKind.Array ? [.. scenes.EnumerateArray().Select(s => s.ToString())] : [];
        start = json.GetProperty("start").Clone();
    }

    public string Data { get; }
    public string Name { get; }
    public int Width { get; }
    public int Height { get; }
    public bool Fullscreen { get; }
    public bool VSync { get; }
    public string Company { get; }

    /// <summary>Игра идёт, даже когда открыто другое окно.</summary>
    public bool InBackground { get; }

    /// <summary>Сцены сборки; первая — с неё игра начинается.</summary>
    public IReadOnlyList<string> Scenes { get; }

    public string Assets => Path.Combine(Data, "Assets");
    /// <summary>Код игры; null — его нет.</summary>
    public byte[]? Code
    {
        get
        {
            if (pack is not null) return pack.Has(CodeName) ? pack.Read(CodeName) : null;
            var open = Path.Combine(AppContext.BaseDirectory, CodeName);
            return File.Exists(open) ? File.ReadAllBytes(open) : null;
        }
    }

    /// <summary>Значок окна; null — обычный.</summary>
    public byte[]? Icon
    {
        get
        {
            if (pack is not null) return pack.Has(IconName) ? pack.Read(IconName) : null;
            var open = Path.Combine(Data, IconName);
            return File.Exists(open) ? File.ReadAllBytes(open) : null;
        }
    }

    /// <summary>Готовые шейдеры, которые приехали вместе с игрой.</summary>
    public string Shaders => Path.Combine(Data, "Shaders", ShaderCache.Platform);

    /// <summary>Сюда игра пишет: сохранения, настройки игрока, журнал.</summary>
    public string User => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Safe(Company.Length > 0 ? Company : "PG Games"), Safe(Name));

    private static string Safe(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    /// <summary>Первое сообщение игре — такое же, как от редактора.</summary>
    public JsonElement Start
    {
        get
        {
            var all = start.EnumerateObject().ToDictionary(p => p.Name, object (p) => p.Value);
            (all["type"], all["project"]) = ("reset", Assets);
            return JsonSerializer.SerializeToElement(all);
        }
    }

    /// <summary>null — рядом нет собранной игры.</summary>
    public static PlayerSetup? Find(string? data = null)
    {
        bool Here(string folder) => File.Exists(Path.Combine(folder, PackName)) || File.Exists(Path.Combine(folder, FileName));
        data ??= new[] { Path.Combine(AppContext.BaseDirectory, "..", DataFolder), Path.Combine(AppContext.BaseDirectory, DataFolder) }.FirstOrDefault(Here);
        if (data is null || !Here(data)) return null;
        var packed = Path.Combine(data, PackName);
        var pack = File.Exists(packed) ? GamePack.Open(packed, PG.Simulation.GameLock.Key() ?? throw new InvalidDataException("no key")) : null;
        using var json = JsonDocument.Parse(pack?.Read(FileName) ?? File.ReadAllBytes(Path.Combine(data, FileName)));
        return new PlayerSetup(Path.GetFullPath(data), json.RootElement, pack);
    }
}

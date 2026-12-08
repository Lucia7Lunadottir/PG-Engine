using System.Text.Json;
using PG.Core;

namespace PG.EditorHost;

/// <summary>Собранная игра: папка Data рядом с программой. Её делает окно «Сборка» (editor/pg_editor/core/game_build.py).</summary>
public sealed class PlayerSetup
{
    public const string FileName = "Game.json", DataFolder = "Data";

    private readonly JsonElement start;

    private PlayerSetup(string data, JsonElement json)
    {
        Data = data;
        var c = new ComponentReader(json);
        Name = c.Text("name", "Game");
        Width = (int)Math.Clamp(c.Float("width", 1280), 320, 7680);
        Height = (int)Math.Clamp(c.Float("height", 720), 200, 4320);
        Fullscreen = c.Bool("fullscreen", true);
        VSync = c.Bool("vsync", true);
        Scenes = json.TryGetProperty("scenes", out var scenes) && scenes.ValueKind == JsonValueKind.Array ? [.. scenes.EnumerateArray().Select(s => s.ToString())] : [];
        start = json.GetProperty("start").Clone();
    }

    public string Data { get; }
    public string Name { get; }
    public int Width { get; }
    public int Height { get; }
    public bool Fullscreen { get; }
    public bool VSync { get; }

    /// <summary>Сцены сборки; первая — с неё игра начинается.</summary>
    public IReadOnlyList<string> Scenes { get; }

    public string Assets => Path.Combine(Data, "Assets");
    public string Code => Path.Combine(AppContext.BaseDirectory, "Game.dll");

    /// <summary>Готовые шейдеры, которые приехали вместе с игрой.</summary>
    public string Shaders => Path.Combine(Data, "Shaders", ShaderCache.Platform);

    /// <summary>Сюда игра пишет: сохранения, настройки игрока, журнал.</summary>
    public string User => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PG Games", string.Concat(Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)));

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
        data ??= new[] { Path.Combine(AppContext.BaseDirectory, "..", DataFolder), Path.Combine(AppContext.BaseDirectory, DataFolder) }.FirstOrDefault(f => File.Exists(Path.Combine(f, FileName)));
        if (data is null || !File.Exists(Path.Combine(data, FileName))) return null;
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(data, FileName)));
        return new PlayerSetup(Path.GetFullPath(data), json.RootElement);
    }
}

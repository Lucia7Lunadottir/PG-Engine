using System.Numerics;
using System.Text.Json;
using PG.Pages;

namespace PG.EditorHost.Shell;

/// <summary>
/// Раскладка хозяина окон — как у редактора на Qt (app/window_parts.py DOCKS): слева «Объекты», справа «Свойства», снизу
/// вкладками «Проект», «Консоль», «Анимация», «Профайлер», «Микшер», «Языки», «Timeline», в середине «Сцена» и «Игра».
/// Какая вкладка выбрана и доли краёв помнятся между запусками (~/.config/pg-engine/shell.json), как раскладка у Qt.
/// Края тянутся мышью за промежуток между областями.
/// </summary>
public sealed class ShellLayout
{
    public const float Tabs = 28, Gap = 4;

    /// <summary>Область: вкладки (имя окна и ключ заголовка) и какая выбрана.</summary>
    public sealed class Region(string name, params (string View, string Title)[] tabs)
    {
        public string Name => name;
        public (string View, string Title)[] Tabs => tabs;
        public int Active { get; set; }
        public UiBox Box { get; set; }
        public string? Shown => tabs.Length > 0 ? tabs[Math.Clamp(Active, 0, tabs.Length - 1)].View : null;
    }

    public Region Left { get; } = new("left", ("hierarchy", "panel.hierarchy"));
    public Region Right { get; } = new("right", ("inspector", "panel.inspector"));
    public Region Bottom { get; } = new("bottom", ("project", "panel.project"), ("console", "panel.console"), ("animation", "panel.animation"),
        ("profiler", "panel.profiler"), ("mixer", "panel.mixer"), ("texts", "panel.texts"), ("timeline", "panel.timeline"));
    public Region Middle { get; } = new("middle", ("scene", "tab.scene"), ("game", "tab.game"));

    public IEnumerable<Region> All => [Left, Right, Bottom, Middle];

    /// <summary>Доли: ширина левого и правого края, высота нижнего.</summary>
    private float left = .18f, right = .26f, bottom = .32f;

    private static readonly string File = Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c ? c : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"), "pg-engine", "shell.json");

    public ShellLayout()
    {
        try
        {
            if (!System.IO.File.Exists(File)) return;
            using var json = JsonDocument.Parse(System.IO.File.ReadAllText(File));
            var root = json.RootElement;
            float Part(string name, float usual, float low, float high) => root.TryGetProperty(name, out var v) && v.TryGetSingle(out var f) ? Math.Clamp(f, low, high) : usual;
            (left, right, bottom) = (Part("left", left, .08f, .45f), Part("right", right, .1f, .5f), Part("bottom", bottom, .1f, .7f));
            foreach (var region in All)
                if (root.TryGetProperty("active", out var active) && active.TryGetProperty(region.Name, out var a) && a.TryGetInt32(out var n)) region.Active = n;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            System.IO.File.WriteAllText(File, JsonSerializer.Serialize(new { left, right, bottom, active = All.ToDictionary(r => r.Name, r => r.Active) }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Разложить окно size по областям (box — вся область, вместе с полоской вкладок).</summary>
    public void Fit(Vector2 size)
    {
        float l = size.X * left, r = size.X * right, b = size.Y * bottom, middleW = size.X - l - r - 2 * Gap, topH = size.Y - b - Gap;
        Left.Box = new UiBox(0, 0, l, size.Y);
        Right.Box = new UiBox(size.X - r, 0, r, size.Y);
        Middle.Box = new UiBox(l + Gap, 0, middleW, topH);
        Bottom.Box = new UiBox(l + Gap, topH + Gap, middleW, b);
    }

    /// <summary>Где окно рисуется (без полоски вкладок); null — его вкладка не выбрана.</summary>
    public UiBox? PlaceOf(string view) =>
        All.FirstOrDefault(r => r.Shown == view) is { } region ? new UiBox(region.Box.X, region.Box.Y + Tabs, region.Box.Width, Math.Max(0, region.Box.Height - Tabs)) : null;

    /// <summary>Вкладки области и где их заголовки (для рисования и щелчков).</summary>
    public IEnumerable<(Region Region, int Index, UiBox Box)> Headers(Func<string, float> width)
    {
        foreach (var region in All)
        {
            float x = region.Box.X + 6;
            for (int i = 0; i < region.Tabs.Length; i++)
            {
                float w = width(region.Tabs[i].Title) + 24;
                yield return (region, i, new UiBox(x, region.Box.Y, w, Tabs));
                x += w + 2;
            }
        }
    }

    /// <summary>Какой край тянут, если нажали здесь: промежуток между областями.</summary>
    public string? EdgeAt(Vector2 at, Vector2 size)
    {
        if (Math.Abs(at.X - Left.Box.Right - Gap / 2) <= Gap) return "left";
        if (Math.Abs(at.X - Right.Box.X + Gap / 2) <= Gap) return "right";
        if (at.X > Middle.Box.X && at.X < Middle.Box.Right && Math.Abs(at.Y - Bottom.Box.Y + Gap / 2) <= Gap) return "bottom";
        return null;
    }

    public void Drag(string edge, Vector2 at, Vector2 size)
    {
        if (edge == "left") left = Math.Clamp(at.X / size.X, .08f, .45f);
        else if (edge == "right") right = Math.Clamp(1 - at.X / size.X, .1f, .5f);
        else if (edge == "bottom") bottom = Math.Clamp(1 - at.Y / size.Y, .1f, .7f);
    }
}

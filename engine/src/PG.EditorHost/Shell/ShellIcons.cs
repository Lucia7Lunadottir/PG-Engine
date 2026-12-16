using PG.Import;

namespace PG.EditorHost.Shell;

/// <summary>
/// Значки окон редактора файлами — как widgets/icons.py file() у Python: «значок-цвет.png» в ~/.cache/pg-engine/icons,
/// рисуется один раз на значок и цвет. Исходники — белые PNG в ShellIcons (растеризованы из тех же SVG): здесь только
/// красятся. Цвет — «#rrggbb» или роль темы (text, subtext).
/// </summary>
public static class ShellIcons
{
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "pg-engine", "icons");
    private static readonly Dictionary<string, string> Roles = new() { ["text"] = "#e8e2e4", ["subtext"] = "#a8a0a6" };
    private static readonly Dictionary<(string, string), string> made = [];

    public static string File(string name, string color)
    {
        if (made.TryGetValue((name, color), out var known)) return known;
        var hex = (color.StartsWith('#') ? color : Roles.GetValueOrDefault(color, "#e8e2e4")).TrimStart('#').ToLowerInvariant();
        var path = Path.Combine(Folder, $"{name}-{hex}.png");
        if (!System.IO.File.Exists(path) && Pictures.Read(Path.Combine(AppContext.BaseDirectory, "Shell", "Icons", name + ".png")) is { } white)
        {
            Directory.CreateDirectory(Folder);
            int r = Convert.ToInt32(hex[0..2], 16), g = Convert.ToInt32(hex[2..4], 16), b = Convert.ToInt32(hex[4..6], 16);
            var rgba = (byte[])white.Rgba.Clone();
            for (int i = 0; i < rgba.Length; i += 4)
                (rgba[i], rgba[i + 1], rgba[i + 2]) = ((byte)(rgba[i] * r / 255), (byte)(rgba[i + 1] * g / 255), (byte)(rgba[i + 2] * b / 255));
            Pictures.WritePng(path, white with { Rgba = rgba });
        }
        return made[(name, color)] = path;
    }
}

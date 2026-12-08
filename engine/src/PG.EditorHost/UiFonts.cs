namespace PG.EditorHost;

/// <summary>Шрифты игры: из @font-face или просто файл .ttf в проекте, похожий на имя: «Noto Serif» — NotoSerif-Regular.ttf.</summary>
public sealed class UiFonts(Func<string?> folder)
{
    private static readonly string[] Plain = ["", "-regular", "-medium"], Heavy = ["-bold", "-semibold", "-extrabold", "-black"];

    private readonly Dictionary<string, string> named = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string>? found;

    /// <summary>@font-face страницы: имя — файл проекта.</summary>
    public void Add(string family, string file) => named[family] = file;

    public void Forget()
    {
        found = null;
        named.Clear();
    }

    public byte[]? Read(string family, bool bold)
    {
        found ??= Look();
        var name = family.Replace(" ", "");
        foreach (var end in bold ? [.. Heavy, .. Plain] : Plain)
            if (found.TryGetValue(name + end, out var path)) return File.ReadAllBytes(path);
        return named.TryGetValue(family, out var file) && folder() is { } home && File.Exists(Path.Combine(home, file)) ? File.ReadAllBytes(Path.Combine(home, file)) : null;
    }

    private Dictionary<string, string> Look()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (folder() is not { } home || !Directory.Exists(home)) return result;
        foreach (var path in Directory.EnumerateFiles(home, "*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
            if (Path.GetExtension(path).ToLowerInvariant() is ".ttf" or ".otf") result.TryAdd(Path.GetFileNameWithoutExtension(path).Replace(" ", ""), path);
        return result;
    }
}

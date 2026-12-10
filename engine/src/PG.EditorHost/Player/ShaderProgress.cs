namespace PG.EditorHost;

/// <summary>
/// Сколько шейдеров собрано при сборке игры. Шейдер — эффект (папка effects/имя), вариант — его сборка под набор настроек (файл .sdfxbc).
/// Сколько всего — по прошлой сборке этой игры (точно) или по кэшу редактора (примерно: там и то, что нужно только редактору).
/// Пишет в stderr строку «shaders: прошло всего вариантов_прошло вариантов_всего точно» — её читает окно сборки (game_build.py).
/// </summary>
public sealed class ShaderProgress : IDisposable
{
    private const string Effects = "effects", Variant = "*.sdfxbc";
    private readonly Dictionary<string, int> expected;
    private readonly bool exact;
    private readonly Timer timer;

    public ShaderProgress(string? reference)
    {
        exact = reference is not null && Environment.GetEnvironmentVariable("PG_SHADER_EXACT") == "1";      // прошлая сборка этой игры
        expected = reference is null ? [] : Count(reference);
        timer = new Timer(_ => Report(), null, 0, 500);
    }

    /// <summary>Эффект → сколько у него вариантов в этой папке кэша.</summary>
    public static Dictionary<string, int> Count(string folder)
    {
        var root = Path.Combine(folder, Effects);
        if (!Directory.Exists(root)) return [];
        try
        {
            return Directory.EnumerateDirectories(root).ToDictionary(d => Path.GetFileName(d), d => Directory.EnumerateFiles(d, Variant).Count());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Строка для окна сборки по тому, что уже собрано.</summary>
    public string Line(Dictionary<string, int> now)
    {
        var names = expected.Keys.Union(now.Keys).ToList();
        int Has(string n) => now.GetValueOrDefault(n);
        int Wants(string n) => Math.Max(expected.GetValueOrDefault(n), Has(n));
        int passed = names.Count(n => Has(n) > 0 && Has(n) >= Wants(n));
        return $"shaders: {passed} {names.Count} {names.Sum(Has)} {names.Sum(Wants)} {(exact ? 1 : 0)}";
    }

    public void Report()
    {
        if (ShaderCache.Folder is { } folder) Console.Error.WriteLine(Line(Count(folder)));
    }

    public void Dispose()
    {
        timer.Dispose();
        Report();
    }
}

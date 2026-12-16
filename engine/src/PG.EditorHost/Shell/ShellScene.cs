using PG.Editor.Core;

namespace PG.EditorHost.Shell;

/// <summary>
/// Открытая сцена хозяина окон: документ ядра на C# (Document — отмена, выделение, правки) с правилами схемы из
/// editor/pg_editor/data/generated (их пишет сборка движка). Поменялось что-то в документе — окнам «changed», они перечитывают.
/// </summary>
public sealed class ShellScene
{
    public SchemaRules Rules { get; }
    public Document Doc { get; }
    public string? Assets { get; }

    /// <summary>Папка data/generated (описания, которые пишет сборка движка).</summary>
    public string GeneratedFolder { get; } = Generated() ?? "";

    public ShellScene(string? assets, string? scene, Action changed)
    {
        Rules = new SchemaRules(Generated() ?? throw new DirectoryNotFoundException("editor/pg_editor/data/generated"));
        Doc = new Document(Rules);
        Assets = assets;
        if ((scene ?? Newest(assets)) is { } path && File.Exists(path)) Doc.Load(path);
        Doc.Changed += (_, _) => changed();
        Doc.Selected += _ => changed();
        Doc.Loaded += changed;
    }

    /// <summary>Сцена, которую правили последней: её и открыть (как открытая в прошлый раз у Python — до раскладки хозяина).</summary>
    private static string? Newest(string? assets) => assets is null ? null :
        Directory.EnumerateFiles(assets, "*.pgscene", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();

    /// <summary>Вверх от сборки движка до editor/pg_editor/data/generated.</summary>
    private static string? Generated()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Path.Combine(dir.FullName, "editor", "pg_editor", "data", "generated") is var found && Directory.Exists(found)) return found;
        return null;
    }
}

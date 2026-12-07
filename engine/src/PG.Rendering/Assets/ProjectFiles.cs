namespace PG.Rendering.Assets;

/// <summary>Файлы проекта по именам вида «Models/Pony.glb».</summary>
public sealed class ProjectFiles
{
    private string? root;

    public void Open(string folder) => root = Path.GetFullPath(folder);

    /// <summary>Полный путь или null, если файла нет либо имя ведёт за пределы проекта.</summary>
    public string? Find(string name)
    {
        if (root is null || name.Length == 0) return null;
        var path = Path.GetFullPath(Path.Combine(root, name));
        return path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.Exists(path) ? path : null;
    }
}

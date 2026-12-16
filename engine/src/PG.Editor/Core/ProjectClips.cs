namespace PG.Editor.Core;

/// <summary>Какие анимации есть в проекте: файлы .anim и .pganim и клипы внутри .glb (перенос с editor core/anim/clips.py).</summary>
public static class ProjectClips
{
    private static readonly string[] Anim = [".anim", ".pganim"];
    private const string Model = ".glb";
    private static readonly Dictionary<string, (DateTime Stamp, List<string> Names)> known = [];        // модели большие: читаем один раз

    private static List<string> Names(string path)
    {
        var stamp = File.GetLastWriteTimeUtc(path);
        lock (known)
        {
            if (!known.TryGetValue(path, out var seen) || seen.Stamp != stamp)
            {
                List<string> names;
                try
                {
                    names = GlbInfo.Animations(path);
                }
                catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException)
                {
                    names = [];
                }
                known[path] = seen = (stamp, names);
            }
            return seen.Names;
        }
    }

    /// <summary>Клипы одного файла так, как их называют компоненты: «Models/Pony.glb#Run».</summary>
    public static List<string> InFile(string project, string path)
    {
        var key = Path.GetRelativePath(project, path).Replace('\\', '/');
        var suffix = Path.GetExtension(path).ToLowerInvariant();
        if (Anim.Contains(suffix)) return [key];
        return suffix == Model ? [.. Names(path).Select(n => $"{key}#{n}")] : [];
    }

    public static List<string> InProject(string project)
    {
        var files = Directory.EnumerateFiles(project, "*", SearchOption.AllDirectories)
            .Where(p => Anim.Concat([Model]).Contains(Path.GetExtension(p).ToLowerInvariant()) && !Path.GetRelativePath(project, p).Replace('\\', '/').Split('/').Any(x => x.StartsWith('.')))
            .Order(Records.PathOrder);
        return [.. files.SelectMany(p => InFile(project, p))];
    }

    /// <summary>Как показать человеку: «Run  (Pony.glb)» или имя файла.</summary>
    public static string Title(string clip)
    {
        int at = clip.IndexOf('#');
        return at >= 0 ? $"{clip[(at + 1)..]}  ({Path.GetFileName(clip[..at])})" : Path.GetFileNameWithoutExtension(clip);
    }
}

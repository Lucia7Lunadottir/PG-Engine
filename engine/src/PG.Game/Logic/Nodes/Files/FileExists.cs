using System.Numerics;

namespace PG.Logic;

public static partial class FilesNodes
{
    /// <summary>Есть ли файл.</summary>
    [LogicNode("Files")]
    public static bool FileExists(string path = "notes.txt") => Files.Exists(path);
}

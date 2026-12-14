using System.Numerics;

namespace PG.Logic;

public static partial class FilesNodes
{
    /// <summary>Удалить файл.</summary>
    [LogicNode("Files")]
    public static void DeleteFile(string path = "notes.txt")
    {
        Files.Delete(path);
    }
}

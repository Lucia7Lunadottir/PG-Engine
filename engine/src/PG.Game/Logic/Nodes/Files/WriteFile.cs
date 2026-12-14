using System.Numerics;

namespace PG.Logic;

public static partial class FilesNodes
{
    /// <summary>Записать текст в файл (WriteAllText), файл в папке игры.</summary>
    [LogicNode("Files")]
    public static void WriteFile(string path = "notes.txt", string text = "")
    {
        Files.WriteAllText(path, text);
    }
}

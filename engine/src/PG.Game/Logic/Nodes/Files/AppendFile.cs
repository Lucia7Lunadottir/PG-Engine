using System.Numerics;

namespace PG.Logic;

public static partial class FilesNodes
{
    /// <summary>Дописать текст в конец файла (AppendAllText).</summary>
    [LogicNode("Files")]
    public static void AppendFile(string path = "notes.txt", string text = "")
    {
        Files.AppendAllText(path, text);
    }
}

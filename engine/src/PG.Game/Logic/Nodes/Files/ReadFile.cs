using System.Numerics;

namespace PG.Logic;

public static partial class FilesNodes
{
    /// <summary>Текст файла (ReadAllText); нет файла — пусто.</summary>
    [LogicNode("Files", Out = "Text")]
    public static string ReadFile(string path = "notes.txt") => Files.ReadAllText(path);
}

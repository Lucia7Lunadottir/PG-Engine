namespace PG.Logic;

public static partial class FilesNodes
{
    /// <summary>Имена файлов в папке игры (Folder пустой — сама папка игры).</summary>
    [LogicNode("Files", Out = "Names")] public static string[] ListFiles(string folder = "") => Files.List(folder);
}

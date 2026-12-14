namespace PG.Logic;

public static partial class FilesNodes
{
    /// <summary>Значение (структура, массив, число) → текст JSON, как JsonUtility.ToJson. Pretty — с отступами, удобно читать.</summary>
    [LogicNode("Files", Out = "Text")] public static string ToJson(object? value, bool pretty = false) => JsonUtility.ToJson(value, pretty);
}

using System.Text.RegularExpressions;

namespace PG.LogicGraph;

/// <summary>Имена в собранном C#: компонент — из имени файла графа, переменные и методы — из номеров узлов.</summary>
public static partial class Names
{
    [GeneratedRegex(@"\W")]
    private static partial Regex NotWord();

    /// <summary>Имя файла → имя C#: буквы, цифры, _; не с цифры («3d» → «Logic3d»).</summary>
    public static string NameOf(string text)
    {
        string clean = NotWord().Replace(text, "");
        if (clean.Length == 0)
            clean = "Logic";
        return char.IsDigit(clean[0]) ? "Logic" + clean : clean;
    }

    /// <summary>Номер узла — в часть имени переменной C#: всё, кроме букв и цифр, — «_».</summary>
    public static string Safe(string node) => NotWord().Replace(node, "_");

    /// <summary>Метод, в который собирается то, что после Delay (движок зовёт его через CallLater).</summary>
    public static string LaterName(string node) => "PgLater_" + Safe(node);

    /// <summary>Метод одного круга цикла, в теле которого ждут (Delay, Walk).</summary>
    public static string LoopName(string node) => "PgLoop_" + Safe(node);
}

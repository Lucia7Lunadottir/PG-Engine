using System.Numerics;

namespace PG.Logic;

public static partial class UINodes
{
    /// <summary>Показать курсор (меню).</summary>
    [LogicNode("UI")]
    public static void CursorFree(bool free = true)
    {
        Ui.CursorFree = free;
    }
}

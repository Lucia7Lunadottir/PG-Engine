namespace PG.Logic;

public static partial class ActionsNodes
{
    /// <summary>Написать в «Консоль», как Debug.Log. Можно подвести что угодно — число, вектор, объект.</summary>
    [LogicNode("Actions")]
    public static void Log([TextArea, Default("Привет")] object? text = null) => Debug.Log(text?.ToString() ?? "");
}

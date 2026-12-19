namespace PG.Logic;

public static partial class DialogueNodes
{
    /// <summary>«Диалог»: поставить флаг сюжета или снять его. Его видят все диалоги (узлы «Условие», «Ответ»).</summary>
    [LogicNode("Dialogue")]
    public static void SetStoryFlag(string name, [Default(true)] bool value) => Story.SetFlag(name, value);
}

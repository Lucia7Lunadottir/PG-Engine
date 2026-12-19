namespace PG.Logic;

public static partial class DialogueNodes
{
    /// <summary>«Диалог»: стоит ли флаг сюжета (их ставят диалоги и код: <c>Story.SetFlag("Ключ")</c>).</summary>
    [LogicNode("Dialogue")]
    public static bool StoryFlag(string name) => Story.Flag(name);
}

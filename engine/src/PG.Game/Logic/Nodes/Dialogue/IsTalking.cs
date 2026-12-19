namespace PG.Logic;

public static partial class DialogueNodes
{
    /// <summary>«Диалог»: идёт ли сейчас разговор.</summary>
    [LogicNode("Dialogue")]
    public static bool IsTalking() => Dialogues.IsOpen;
}

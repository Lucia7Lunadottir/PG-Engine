namespace PG.Logic;

public static partial class DialogueNodes
{
    /// <summary>«Диалог»: заговорить с объектом — его компонент Talk и его диалог. Уже идёт разговор — ничего.</summary>
    [LogicNode("Dialogue")]
    public static void StartDialogue(ObjectLink who) => Dialogues.Start(who);
}

namespace PG.Logic;

public static partial class BehaviourNodes
{
    /// <summary>«Поведение»: событие для переходов «Событие» (например, «Позвали»). Сработает в следующем кадре.</summary>
    [LogicNode("Behaviour")]
    public static void SendBehaviourEvent(ObjectLink target, string name)
    {
        if (target.Has<Behaviour>()) target.Get<Behaviour>().Send(name);
    }
}

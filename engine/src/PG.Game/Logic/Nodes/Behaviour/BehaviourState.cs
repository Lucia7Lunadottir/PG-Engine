namespace PG.Logic;

public static partial class BehaviourNodes
{
    /// <summary>«Поведение»: имя текущего состояния («» — нет «Поведения»).</summary>
    [LogicNode("Behaviour", Out = "Value")]
    public static string BehaviourState(ObjectLink target) => target.Has<Behaviour>() ? target.Get<Behaviour>().State : "";
}

namespace PG.Logic;

public static partial class ObjectsNodes
{
    /// <summary>Перестать кружить: объект остаётся там, где был.</summary>
    [LogicNode("Objects")] public static void StopCircling(ObjectLink who) => who.StopCircling();
}

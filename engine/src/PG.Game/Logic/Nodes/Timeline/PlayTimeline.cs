using System.Numerics;

namespace PG.Logic;

public static partial class TimelineNodes
{
    /// <summary>Запустить Timeline объекта (компонент Director): с начала или дальше после паузы. Target без провода — этот же объект.</summary>
    [LogicNode("Timeline")]
    public static void PlayTimeline(ObjectLink target)
    {
        target.Director.Play();
    }
}

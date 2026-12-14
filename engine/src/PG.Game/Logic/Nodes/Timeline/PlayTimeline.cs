namespace PG.Logic;

public static partial class TimelineNodes
{
    /// <summary>
    /// Запустить Timeline объекта (компонент Director): с начала или дальше после паузы. Target без провода — этот же объект.
    /// Timeline — другой файл .pgtimeline: Director переключится на него и сыграет с начала; пусто — свой Timeline.
    /// </summary>
    [LogicNode("Timeline")]
    public static void PlayTimeline(ObjectLink target, TimelineLink timeline = default)
    {
        target.Director.Play(timeline);
    }
}

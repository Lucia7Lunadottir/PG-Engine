using System.Numerics;

namespace PG.Logic;

public static partial class UINodes
{
    /// <summary>Ползунок: прочитать значение.</summary>
    [LogicNode("UI", Out = "Value")]
    public static float SliderValue(ObjectLink target) => target.Get<PG.UI.Slider>().Value;
}

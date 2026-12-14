using System.Numerics;

namespace PG.Logic;

public static partial class UINodes
{
    /// <summary>Ползунок: значение.</summary>
    [LogicNode("UI")]
    public static void SetSlider(ObjectLink target, float value = 0)
    {
        var slider = target.Get<PG.UI.Slider>();
        slider.Value = value;
        target.Set(slider);
    }
}

using System.Numerics;

namespace PG.Logic;

public static partial class UINodes
{
    /// <summary>Картинка холста: заполнение (полоса здоровья).</summary>
    [LogicNode("UI")]
    public static void SetFill(ObjectLink target, float amount = 1)
    {
        var image = target.Get<PG.UI.Image>();
        image.FillAmount = Math.Clamp(amount, 0f, 1f);
        target.Set(image);
    }
}

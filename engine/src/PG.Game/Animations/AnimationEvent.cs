namespace PG;

/// <summary>
/// Анимация дошла до события. Параметр метода внутри компонента:
/// <c>void OnAnimationEvent(AnimationEvent e) { if (e.Name == "Step") … }</c>
/// </summary>
public readonly struct AnimationEvent(string name)
{
    /// <summary>Название события в окне «Анимация»; у клипа из Unity — имя функции.</summary>
    public string Name => name;
}

namespace PG;

/// <summary>
/// Система: правило для всех объектов, у которых есть нужные компоненты.
/// Вызывается каждый кадр. <c>ref</c> — меняю, <c>in</c> — только читаю.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SystemAttribute : Attribute
{
    /// <summary>Чем меньше число, тем раньше выполняется.</summary>
    public int Order { get; init; }
}

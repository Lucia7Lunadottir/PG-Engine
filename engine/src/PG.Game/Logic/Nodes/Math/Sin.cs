namespace PG.Logic;

public static partial class MathNodes
{
    /// <summary>Синус угла x в радианах: качание от −1 до 1 (покачивание, волна, мигание).</summary>
    [LogicNode("Math")] public static float Sin(float x) => MathF.Sin(x);
}
